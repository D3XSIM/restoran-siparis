using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

public record ChosenOption(string? Group, string? Name);
public record NewItem(int ProductId, int Quantity, string? Note, List<ChosenOption>? Options = null);
public record SubmitItemsRequest(Guid SubmissionId, List<NewItem>? Items);
public record NewTakeawayRequest(Guid SubmissionId, List<NewItem>? Items, CustomerDto? Customer);
public record MoveRequest(int TableId);
public record MergeRequest(int IntoOrderId);
public record CancelItemRequest(int Quantity, string? Reason);
public record ItemStatusRequest(List<int>? ItemIds, ItemStatus Status);
public record DiscountRequest(int Percent, long Amount);
public record PaymentRequest(Guid PaymentId, PaymentMethod Method, long Amount);

public class OrderService(AppDb db, LiveNotifier live, KitchenPrintWorker kitchenPrinter, TimeProvider time)
{
    /// <summary>Peşin ödenen hesabın ürünleri bu süre mutfakta bekler. Ekran yerine fiş kullanan mutfakta "Hazır" diyen olmaz.</summary>
    private static readonly long KeepPaidInKitchen = (long)TimeSpan.FromHours(3).TotalMilliseconds;

    private long Now => time.GetUtcNow().ToUnixTimeMilliseconds();

    public async Task<List<SectionDto>> GetTablesAsync()
    {
        var sections = await db.Sections.AsNoTracking()
            .Include(s => s.Tables.Where(t => !t.IsDeleted))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync();
        var orders = await db.Orders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Items).Include(o => o.Payments)
            .Where(o => o.IsOpen && o.TableId != null).ToDictionaryAsync(o => o.TableId!.Value);

        return [.. sections.Select(s => new SectionDto(s.Id, s.Name, s.SortOrder,
            [.. s.Tables.OrderBy(t => t.SortOrder).ThenBy(t => t.Id)
                .Select(t => new TableDto(t.Id, t.Name, t.SortOrder, orders.TryGetValue(t.Id, out var order) ? Summarize(order) : null))]))];
    }

    public async Task<List<TakeawayDto>> GetTakeawaysAsync()
    {
        var orders = await db.Orders.AsNoTracking().AsSplitQuery()
            .Include(o => o.Items).Include(o => o.Payments)
            .Where(o => o.IsOpen && o.TableId == null).OrderBy(o => o.Id).ToListAsync();
        return [.. orders.Select(o => new TakeawayDto(o.Id, o.TableName, Summarize(o)))];
    }

    private static TableOrderDto Summarize(Order order)
    {
        var totals = OrderMath.Calculate(order);
        var active = order.Items.Where(i => i.Status != ItemStatus.Cancelled).ToList();
        return new(order.Id, order.OpenedAt, totals.Total, totals.Remaining, active.Sum(i => i.Quantity),
            active.Where(i => i.Status == ItemStatus.Ready).Sum(i => i.Quantity));
    }

    public async Task<OrderDto?> GetOpenOrderAsync(int tableId)
    {
        if (!await db.Tables.AnyAsync(t => t.Id == tableId && !t.IsDeleted)) throw AppException.NotFound("Masa bulunamadı.");
        var id = await db.Orders.Where(o => o.TableId == tableId && o.IsOpen).Select(o => (int?)o.Id).FirstOrDefaultAsync();
        return id is null ? null : OrderDto.From(await LoadAsync(id.Value));
    }

    public async Task<OrderDto?> GetOpenTakeawayAsync(int orderId)
    {
        var isOpen = await db.Orders.AnyAsync(o => o.Id == orderId && o.TableId == null && o.IsOpen);
        return isOpen ? OrderDto.From(await LoadAsync(orderId)) : null;
    }

    /// <summary>Ürünleri masaya ekler; masa boşsa hesap açar.</summary>
    public Task<OrderDto> SubmitAsync(int tableId, SubmitItemsRequest request, Device device) =>
        SubmitAsync(request, device, async () =>
        {
            var table = await FindTableAsync(tableId);
            return await db.Orders.Include(o => o.Items).Include(o => o.Payments).AsSplitQuery()
                    .FirstOrDefaultAsync(o => o.TableId == tableId && o.IsOpen)
                ?? Open(new Order { TableId = table.Id, TableName = table.Name });
        });

    /// <summary>Paket siparişi ilk ürünleriyle birlikte açılır; yarım bırakılan sipariş kayıt oluşturmaz.</summary>
    public Task<OrderDto> SubmitNewTakeawayAsync(NewTakeawayRequest request, Device device) =>
        SubmitAsync(new(request.SubmissionId, request.Items), device, () =>
        {
            var order = new Order();
            Assign(order, request.Customer);
            return Task.FromResult(Open(order));
        });

    public Task<OrderDto> SubmitToTakeawayAsync(int orderId, SubmitItemsRequest request, Device device) =>
        SubmitAsync(request, device, () => LoadOpenTakeawayAsync(orderId));

    public async Task<OrderDto> SetCustomerAsync(int orderId, CustomerDto request)
    {
        var order = await db.InTransactionAsync(async () =>
        {
            var current = await LoadOpenTakeawayAsync(orderId);
            Assign(current, request);
            await db.SaveChangesAsync();
            return current;
        });
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen);
        return OrderDto.From(order);
    }

    private static void Assign(Order order, CustomerDto? customer)
    {
        order.CustomerName = Guard.Text(customer?.Name, "Müşteri adı", 60);
        order.CustomerPhone = Guard.OptionalText(customer?.Phone, "Telefon", 30);
        order.CustomerAddress = Guard.OptionalText(customer?.Address, "Adres", 300);
        order.TableName = $"{(order.CustomerAddress == "" ? "Gel-al" : "Paket")}: {order.CustomerName}";
    }

    private Order Open(Order order)
    {
        order.OpenedAt = Now;
        db.Orders.Add(order);
        return order;
    }

    /// <summary>Stok, siparişle aynı işlem içinde düşer.</summary>
    private async Task<OrderDto> SubmitAsync(SubmitItemsRequest request, Device device, Func<Task<Order>> findOrder)
    {
        Guard.ClientId(request.SubmissionId);
        var lines = request.Items ?? [];
        if (lines.Count is 0 or > 100) throw AppException.BadRequest("Siparişte 1 ile 100 arası satır olmalı.");
        foreach (var line in lines) Guard.Range(line.Quantity, "Adet", 1, 99);

        var stockChanged = false;
        var order = await db.InTransactionAsync(async () =>
        {
            var previous = await db.Submissions.FindAsync(request.SubmissionId);
            if (previous is not null) return await LoadAsync(previous.OrderId);

            var current = await findOrder();
            var ids = lines.Select(l => l.ProductId).Distinct().ToList();
            var added = new List<OrderItem>();
            var products = await db.Products.Include(p => p.Category).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

            foreach (var line in lines)
            {
                if (!products.TryGetValue(line.ProductId, out var product) || product.IsDeleted)
                    throw AppException.Conflict("Siparişteki bir ürün menüden kaldırılmış. Çıkarıp tekrar deneyin.");
                if (!product.IsAvailable) throw AppException.Conflict($"{product.Name} şu anda satışa kapalı.");
                if (product.TrackStock)
                {
                    if (product.Stock < line.Quantity)
                        throw AppException.Conflict(product.Stock == 0
                            ? $"{product.Name} tükendi."
                            : $"{product.Name} için yeterli stok yok. Kalan: {product.Stock}");
                    product.Stock -= line.Quantity;
                    stockChanged = true;
                }
                var options = FindOptions(product, line.Options ?? []);
                added.Add(new OrderItem
                {
                    SubmissionId = request.SubmissionId,
                    ProductId = product.Id,
                    ProductName = product.Name,
                    Options = string.Join(", ", options.Select(o => o.Name)),
                    UnitPrice = product.Price + options.Sum(o => o.Price),
                    Quantity = line.Quantity,
                    Note = Guard.OptionalText(line.Note, "Not", 200),
                    ForKitchen = product.Category.SendToKitchen,
                    Status = product.Category.SendToKitchen ? ItemStatus.Waiting : ItemStatus.Served,
                    StockDeducted = product.TrackStock,
                    CreatedBy = device.Name,
                    CreatedAt = Now,
                    StatusChangedAt = Now
                });
            }
            current.Items.AddRange(added);
            var forKitchen = added.Where(i => i.ForKitchen).ToList();
            if (forKitchen.Count > 0)
                await PrintInKitchenAsync(at => Receipts.ForKitchen(current.TableName, forKitchen, device.Name, at));
            await db.SaveChangesAsync();
            db.Submissions.Add(new Submission { Id = request.SubmissionId, OrderId = current.Id, CreatedAt = Now });
            await db.SaveChangesAsync();
            return current;
        });

        kitchenPrinter.Wake();
        await live.ChangedAsync(stockChanged ? [Topics.Tables, Topics.Kitchen, Topics.Menu] : [Topics.Tables, Topics.Kitchen]);
        return OrderDto.From(order);
    }

    /// <summary>Mutfak yazıcısı seçiliyse fişi sıraya koyar; siparişle birlikte kaydedilir.</summary>
    private async Task PrintInKitchenAsync(Func<DateTime, Receipt> create)
    {
        if ((await db.GetBusinessAsync()).KitchenPrinter is not null)
            db.PrintJobs.Add(new PrintJob { CreatedAt = Now, Receipt = create(time.GetLocalNow().DateTime) });
    }

    /// <summary>Fiyatı cihaz değil menü belirler. Telefonda bekleyen sipariş menünün eski hâlinden kalmış olabilir.</summary>
    private static List<ProductOption> FindOptions(Product product, List<ChosenOption> chosen)
    {
        var found = new List<ProductOption>();
        foreach (var group in product.OptionGroups)
        {
            var options = group.Options.Where(o => chosen.Contains(new(group.Name, o.Name))).ToList();
            if (!group.IsMultiple && options.Count != 1) throw Changed();
            found.AddRange(options);
        }
        return found.Count == chosen.Count ? found : throw Changed();

        AppException Changed() => AppException.Conflict($"{product.Name} için seçenekler değişmiş. Ürünü çıkarıp yeniden ekleyin.");
    }

    public async Task<OrderDto> MoveAsync(int orderId, int targetTableId)
    {
        var order = await db.InTransactionAsync(async () =>
        {
            var current = await LoadOpenAsync(orderId);
            if (current.TableId is null) throw AppException.Conflict("Paket siparişi masaya taşınamaz.");
            var target = await FindTableAsync(targetTableId);
            if (await db.Orders.AnyAsync(o => o.TableId == targetTableId && o.IsOpen))
                throw AppException.Conflict($"{target.Name} dolu. Boş bir masa seçin.");
            current.TableId = target.Id;
            current.TableName = target.Name;
            await db.SaveChangesAsync();
            return current;
        });
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen);
        return OrderDto.From(order);
    }

    /// <summary>İki masanın hesabını tek hesapta toplar; taşınan hesabın masası boşalır. Ürünler ve ödemeler olduğu gibi kalır.</summary>
    public async Task<OrderDto> MergeAsync(int orderId, int intoOrderId)
    {
        if (orderId == intoOrderId) throw AppException.BadRequest("Hesap kendisiyle birleştirilemez.");
        var order = await db.InTransactionAsync(async () =>
        {
            var source = await LoadOpenAsync(orderId);
            var target = await LoadOpenAsync(intoOrderId);
            if (source.TableId is null || target.TableId is null) throw AppException.Conflict("Yalnızca masa hesapları birleştirilebilir.");

            // Bir masanın yüzde indirimi ötekinin ürünlerine yayılmasın; iki indirim tutar olarak toplanır.
            target.DiscountAmount = OrderMath.Calculate(source).Discount + OrderMath.Calculate(target).Discount;
            target.DiscountPercent = 0;
            target.OpenedAt = Math.Min(source.OpenedAt, target.OpenedAt);
            await db.SaveChangesAsync();

            await db.OrderItems.Where(i => i.OrderId == orderId).ExecuteUpdateAsync(i => i.SetProperty(x => x.OrderId, intoOrderId));
            await db.Payments.Where(p => p.OrderId == orderId).ExecuteUpdateAsync(p => p.SetProperty(x => x.OrderId, intoOrderId));
            // Yanıtı alınamamış bir gönderim yeniden denenirse birleşen hesabı bulsun.
            await db.Submissions.Where(s => s.OrderId == orderId).ExecuteUpdateAsync(s => s.SetProperty(x => x.OrderId, intoOrderId));
            await db.Orders.Where(o => o.Id == orderId).ExecuteDeleteAsync();

            db.ChangeTracker.Clear(); // Toplu güncelleme yüklü nesnelere yansımaz.
            return await LoadAsync(intoOrderId);
        });
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen);
        return OrderDto.From(order);
    }

    /// <summary>Satırın tamamını veya bir kısmını iptal eder. Kayıt silinmez, stok geri eklenir.</summary>
    public async Task<OrderDto> CancelItemAsync(int itemId, CancelItemRequest request, Device device)
    {
        var reason = Guard.OptionalText(request.Reason, "İptal nedeni", 200);
        var order = await db.InTransactionAsync(async () =>
        {
            var orderId = await db.OrderItems.Where(i => i.Id == itemId).Select(i => (int?)i.OrderId).FirstOrDefaultAsync()
                ?? throw AppException.NotFound("Sipariş satırı bulunamadı.");
            var current = await LoadOpenAsync(orderId);
            var item = current.Items.Single(i => i.Id == itemId);
            if (item.Status == ItemStatus.Cancelled) throw AppException.Conflict("Bu satır zaten iptal edilmiş.");
            if (device.Role != DeviceRole.Till && item.ForKitchen && item.Status != ItemStatus.Waiting)
                throw AppException.Forbidden("Hazırlanmaya başlanan ürünü yalnızca kasa iptal edebilir.");
            Guard.Range(request.Quantity, "İptal adedi", 1, item.Quantity);

            if (item.ForKitchen && item.Status is (ItemStatus.Waiting or ItemStatus.Preparing))
                await PrintInKitchenAsync(at => Receipts.ForCancelled(current.TableName, item, request.Quantity, reason, device.Name, at));

            var cancelled = item;
            if (request.Quantity < item.Quantity)
            {
                item.Quantity -= request.Quantity;
                cancelled = new OrderItem
                {
                    SubmissionId = item.SubmissionId, ProductId = item.ProductId, ProductName = item.ProductName, Options = item.Options,
                    UnitPrice = item.UnitPrice, Quantity = request.Quantity, Note = item.Note, ForKitchen = item.ForKitchen,
                    StockDeducted = item.StockDeducted, CreatedBy = item.CreatedBy, CreatedAt = item.CreatedAt
                };
                current.Items.Add(cancelled);
            }
            cancelled.Status = ItemStatus.Cancelled;
            cancelled.StatusChangedAt = Now;
            cancelled.CancelReason = reason;
            cancelled.CancelledBy = device.Name;

            if (cancelled.StockDeducted)
            {
                var product = await db.Products.SingleAsync(p => p.Id == cancelled.ProductId);
                product.Stock += cancelled.Quantity;
                cancelled.StockDeducted = false;
            }

            EnsurePaidIsCovered(current);
            // Hiç geçerli ürün kalmadıysa masa boşa çıkar.
            if (current.Items.All(i => i.Status == ItemStatus.Cancelled)) Close(current);
            await db.SaveChangesAsync();
            return current;
        });
        kitchenPrinter.Wake();
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen, Topics.Menu);
        return OrderDto.From(order);
    }

    public async Task SetStatusAsync(ItemStatusRequest request, Device device)
    {
        var ids = (request.ItemIds ?? []).Distinct().ToList();
        if (ids.Count is 0 or > 200) throw AppException.BadRequest("Güncellenecek ürün seçilmedi.");

        await db.InTransactionAsync(async () =>
        {
            var items = await db.OrderItems.Where(i => ids.Contains(i.Id)).ToListAsync();
            if (items.Count != ids.Count) throw AppException.NotFound("Sipariş satırı bulunamadı.");
            foreach (var item in items)
            {
                if (item.Status == request.Status) continue; // Başka bir cihaz aynı işareti koymuş.
                if (!CanChange(item.Status, request.Status, device.Role))
                    throw AppException.Conflict($"{item.ProductName} bu duruma geçirilemez. Liste değişmiş olabilir.");
                item.Status = request.Status;
                item.StatusChangedAt = Now;
            }
            if (request.Status == ItemStatus.Served)
                foreach (var orderId in items.Select(i => i.OrderId).Distinct().ToList())
                    if (await LoadAsync(orderId) is { IsOpen: true, TableId: null } takeaway && IsFinished(takeaway)) Close(takeaway);
            await db.SaveChangesAsync();
        });
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen);
    }

    internal static bool CanChange(ItemStatus from, ItemStatus to, DeviceRole role) => (from, to) switch
    {
        (ItemStatus.Waiting, ItemStatus.Preparing) or (ItemStatus.Waiting, ItemStatus.Ready)
            or (ItemStatus.Preparing, ItemStatus.Ready) or (ItemStatus.Preparing, ItemStatus.Waiting)
            or (ItemStatus.Ready, ItemStatus.Preparing) => role is DeviceRole.Kitchen or DeviceRole.Till,
        (ItemStatus.Ready, ItemStatus.Served) => true,
        _ => false
    };

    public async Task<List<KitchenTicketDto>> GetKitchenAsync()
    {
        // Peşin ödenip kapatılan hesabın ürünleri de hazır olana kadar mutfakta kalır.
        var oldestPaid = Now - KeepPaidInKitchen;
        var items = await db.OrderItems.AsNoTracking().Include(i => i.Order)
            .Where(i => i.ForKitchen && (((i.Status == ItemStatus.Waiting || i.Status == ItemStatus.Preparing)
                && (i.Order.IsOpen || i.CreatedAt > oldestPaid)) || (i.Status == ItemStatus.Ready && i.Order.IsOpen)))
            .OrderBy(i => i.Id).ToListAsync();

        return [.. items.GroupBy(i => i.SubmissionId)
            .Select(g => new KitchenTicketDto(g.Key, g.First().Order.TableName, g.First().CreatedBy, g.First().CreatedAt,
                [.. g.Select(i => new KitchenItemDto(i.Id, i.ProductName, i.Options, i.Quantity, i.Note, i.Status, i.StatusChangedAt))]))
            .OrderBy(t => t.CreatedAt)];
    }

    public async Task<OrderDto> SetDiscountAsync(int orderId, DiscountRequest request)
    {
        Guard.Range(request.Percent, "İndirim yüzdesi", 0, 100);
        Guard.Amount(request.Amount, "İndirim tutarı");
        if (request.Percent > 0 && request.Amount > 0)
            throw AppException.BadRequest("Yüzde ve tutar indirimi birlikte kullanılamaz.");

        var order = await db.InTransactionAsync(async () =>
        {
            var current = await LoadOpenAsync(orderId);
            current.DiscountPercent = request.Percent;
            current.DiscountAmount = request.Amount;
            EnsurePaidIsCovered(current);
            await db.SaveChangesAsync();
            return current;
        });
        await live.ChangedAsync(Topics.Tables);
        return OrderDto.From(order);
    }

    /// <summary>Ödeme ekler; borç kalmadıysa hesabı kapatır. Peşin ödenen paket ise teslim edilene kadar açık kalır.</summary>
    public async Task<OrderDto> PayAsync(int orderId, PaymentRequest request, Device device)
    {
        Guard.ClientId(request.PaymentId);
        Guard.Amount(request.Amount, "Ödeme tutarı", min: 1);
        if (!Enum.IsDefined(request.Method)) throw AppException.BadRequest("Ödeme türü geçerli değil.");

        var order = await db.InTransactionAsync(async () =>
        {
            var previous = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == request.PaymentId);
            if (previous is not null)
            {
                if (previous.OrderId != orderId) throw AppException.Conflict("Bu ödeme başka bir hesaba ait.");
                return await LoadAsync(previous.OrderId);
            }

            var current = await LoadOpenAsync(orderId);
            var remaining = OrderMath.Calculate(current).Remaining;
            if (request.Amount > remaining)
                throw AppException.Conflict("Ödeme kalan tutardan fazla. Hesap başka bir cihazda değişmiş olabilir.");
            db.Payments.Add(new Payment
            {
                Id = request.PaymentId, OrderId = orderId, Method = request.Method,
                Amount = request.Amount, CreatedBy = device.Name, CreatedAt = Now
            });
            if (IsFinished(current)) Close(current);
            await db.SaveChangesAsync();
            return current;
        });
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen);
        return OrderDto.From(order);
    }

    public async Task<OrderDto> VoidPaymentAsync(Guid paymentId)
    {
        var order = await db.InTransactionAsync(async () =>
        {
            var payment = await db.Payments.FindAsync(paymentId) ?? throw AppException.NotFound("Ödeme bulunamadı.");
            var current = await LoadOpenAsync(payment.OrderId);
            payment.VoidedAt ??= Now;
            await db.SaveChangesAsync();
            return current;
        });
        await live.ChangedAsync(Topics.Tables);
        return OrderDto.From(order);
    }

    /// <summary>Borcu kalmayan (ör. %100 indirimli) hesabı ödeme almadan kapatır. Paket siparişi teslim edilmiş sayılır.</summary>
    public async Task<OrderDto> CloseAsync(int orderId)
    {
        var order = await db.InTransactionAsync(async () =>
        {
            var current = await LoadOpenAsync(orderId);
            if (OrderMath.Calculate(current).Remaining != 0)
                throw AppException.Conflict("Ödenmemiş tutar varken hesap kapatılamaz.");
            if (current.TableId is null)
                foreach (var item in current.Items.Where(IsUndelivered))
                {
                    item.Status = ItemStatus.Served;
                    item.StatusChangedAt = Now;
                }
            Close(current);
            await db.SaveChangesAsync();
            return current;
        });
        await live.ChangedAsync(Topics.Tables, Topics.Kitchen);
        return OrderDto.From(order);
    }

    private static bool IsUndelivered(OrderItem item) => item.Status is not (ItemStatus.Served or ItemStatus.Cancelled);

    private static bool IsFinished(Order order) =>
        OrderMath.Calculate(order).Remaining == 0 && (order.TableId is not null || !order.Items.Any(IsUndelivered));

    private void Close(Order order)
    {
        order.IsOpen = false;
        order.ClosedAt = Now;
    }

    private static void EnsurePaidIsCovered(Order order)
    {
        if (OrderMath.Calculate(order).Remaining < 0)
            throw AppException.Conflict("Alınan ödeme yeni toplamdan fazla kalıyor. Önce ödemeyi geri alın.");
    }

    private async Task<DiningTable> FindTableAsync(int id) =>
        await db.Tables.FirstOrDefaultAsync(t => t.Id == id && !t.IsDeleted) ?? throw AppException.NotFound("Masa bulunamadı.");

    private async Task<Order> LoadAsync(int id) =>
        await db.Orders.Include(o => o.Items).Include(o => o.Payments).AsSplitQuery().FirstOrDefaultAsync(o => o.Id == id)
        ?? throw AppException.NotFound("Hesap bulunamadı.");

    private async Task<Order> LoadOpenTakeawayAsync(int id)
    {
        var order = await LoadOpenAsync(id);
        return order.TableId is null ? order : throw AppException.NotFound("Paket siparişi bulunamadı.");
    }

    private async Task<Order> LoadOpenAsync(int id)
    {
        var order = await LoadAsync(id);
        return order.IsOpen ? order : throw AppException.Conflict("Bu hesap kapatılmış.");
    }
}
