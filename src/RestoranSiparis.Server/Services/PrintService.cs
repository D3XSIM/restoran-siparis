using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <param name="KitchenProblem">Mutfak fişi çıkmıyorsa nedeni.</param>
public record PrintingDto(bool CanPrintBill, string? KitchenProblem);

/// <param name="Kitchen">Boşsa mutfak fişi basılmaz.</param>
/// <param name="Bill">Boşsa hesap yazdırılamaz.</param>
public record PrintersDto(List<string> Printers, string? Kitchen, string? Bill);
public record PrintersRequest(string? Kitchen, string? Bill);
public record TestPrintRequest(string? Printer);

/// <summary>Yazıcı seçimi ve hesap fişi.</summary>
public class PrintService(AppDb db, IReceiptPrinter printer, KitchenPrintWorker kitchen, LiveNotifier live, ErrorLog errors, TimeProvider time)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public async Task<PrintingDto> GetStateAsync() => new((await db.GetBusinessAsync()).BillPrinter is not null, kitchen.Problem);

    public async Task<PrintersDto> GetPrintersAsync() => Describe(await db.GetBusinessAsync());

    public async Task<PrintersDto> SelectAsync(PrintersRequest request)
    {
        var business = await db.GetBusinessAsync();
        business.KitchenPrinter = Valid(request.Kitchen, business.KitchenPrinter);
        business.BillPrinter = Valid(request.Bill, business.BillPrinter);
        await db.SaveChangesAsync();
        if (business.KitchenPrinter is null) await db.PrintJobs.ExecuteDeleteAsync();
        kitchen.Wake();
        await live.ChangedAsync(Topics.Printing);
        return Describe(business);
    }

    public async Task TestAsync(TestPrintRequest request)
    {
        var name = Valid(request.Printer, null) ?? throw AppException.BadRequest("Önce bir yazıcı seçin.");
        await PrintAsync(name, Receipts.ForTest(await db.GetBusinessAsync(), LocalNow));
    }

    public async Task PrintBillAsync(int orderId)
    {
        var business = await db.GetBusinessAsync();
        var name = business.BillPrinter ?? throw AppException.Conflict("Hesap yazıcısı seçilmemiş. Admin panelinde Cihazlar sayfasından seçin.");
        var order = await db.Orders.AsNoTracking().AsSplitQuery().Include(o => o.Items).Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.Id == orderId) ?? throw AppException.NotFound("Hesap bulunamadı.");
        await PrintAsync(name, Receipts.ForBill(order, business, LocalNow));
    }

    /// <summary>Düğmeye basan kişi bekliyor; yazdırılamazsa sonradan kendiliğinden basılmaz.</summary>
    private async Task PrintAsync(string name, Receipt receipt)
    {
        try
        {
            await Task.Run(() => printer.Print(name, receipt)).WaitAsync(Timeout);
        }
        catch (Exception e)
        {
            errors.Write($"Fiş, {name}", e);
            throw AppException.Conflict($"{name} yazdıramadı. Yazıcının açık ve bağlı olduğunu kontrol edin.");
        }
        if (await Task.Run(() => printer.FindProblem(name)).WaitAsync(Timeout) is { } problem)
            throw AppException.Conflict($"{problem}. Sorun giderilince fiş kendiliğinden çıkar, yeniden basmayın.");
    }

    private PrintersDto Describe(Business business) => new(printer.FindAll(), business.KitchenPrinter, business.BillPrinter);

    /// <summary>Seçili yazıcı o sırada bulunamasa da seçim korunabilir.</summary>
    private string? Valid(string? name, string? current)
    {
        if (string.IsNullOrEmpty(name)) return null;
        return name == current || printer.FindAll().Contains(name) ? name : throw AppException.NotFound("Yazıcı bulunamadı. Windows'ta kurulu olduğunu kontrol edin.");
    }

    private DateTime LocalNow => time.GetLocalNow().DateTime;
}
