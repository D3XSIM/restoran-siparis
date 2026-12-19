using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;
using RestoranSiparis.Server.Security;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Server.Api;

public static class Endpoints
{
    private const DeviceRole Till = DeviceRole.Till, Waiter = DeviceRole.Waiter, Kitchen = DeviceRole.Kitchen;

    public static void Map(IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        // Yalnızca bu üçü eşleşmemiş cihaza açıktır. Menü de ancak admin QR menüyü açtıysa görünür.
        api.MapGet("/public", (BusinessService business) => business.GetAppearanceAsync());
        api.MapGet("/public/menu", (MenuService menu) => menu.GetPublicAsync());
        api.MapPost("/pair", (PairRequest request, DeviceService devices) => devices.PairAsync(request));

        MapDaily(api.MapGroup("").AllowRoles(Till, Waiter, Kitchen));
        MapAdmin(api.MapGroup("/admin").AllowRoles(Till));
    }

    private static void MapDaily(RouteGroupBuilder api)
    {
        api.MapGet("/me", (HttpContext http) => new { http.Device().Name, http.Device().Role });
        api.MapPut("/me", (RenameRequest request, DeviceService devices, HttpContext http) =>
            devices.RenameAsync(http.Device(), request)).AllowRoles(Waiter);

        api.MapGet("/menu", (MenuService menu) => menu.GetAsync()).AllowRoles(Till, Waiter);
        api.MapGet("/tables", (OrderService orders) => orders.GetTablesAsync()).AllowRoles(Till, Waiter);
        api.MapGet("/tables/{id:int}/order", async (int id, OrderService orders) =>
            Results.Json(await orders.GetOpenOrderAsync(id))).AllowRoles(Till, Waiter);
        api.MapPost("/tables/{id:int}/items", (int id, SubmitItemsRequest request, OrderService orders, HttpContext http) =>
            orders.SubmitAsync(id, request, http.Device())).AllowRoles(Till, Waiter);
        api.MapGet("/takeaway", (OrderService orders) => orders.GetTakeawaysAsync()).AllowRoles(Till, Waiter);
        api.MapPost("/takeaway", (NewTakeawayRequest request, OrderService orders, HttpContext http) =>
            orders.SubmitNewTakeawayAsync(request, http.Device())).AllowRoles(Till, Waiter);
        api.MapGet("/takeaway/{id:int}", async (int id, OrderService orders) =>
            Results.Json(await orders.GetOpenTakeawayAsync(id))).AllowRoles(Till, Waiter);
        api.MapPost("/takeaway/{id:int}/items", (int id, SubmitItemsRequest request, OrderService orders, HttpContext http) =>
            orders.SubmitToTakeawayAsync(id, request, http.Device())).AllowRoles(Till, Waiter);
        api.MapPut("/takeaway/{id:int}/customer", (int id, CustomerDto request, OrderService orders) =>
            orders.SetCustomerAsync(id, request)).AllowRoles(Till, Waiter);
        api.MapPost("/orders/{id:int}/move", (int id, MoveRequest request, OrderService orders) =>
            orders.MoveAsync(id, request.TableId)).AllowRoles(Till, Waiter);
        api.MapPost("/orders/{id:int}/merge", (int id, MergeRequest request, OrderService orders) =>
            orders.MergeAsync(id, request.IntoOrderId)).AllowRoles(Till, Waiter);
        api.MapPost("/items/{id:int}/cancel", (int id, CancelItemRequest request, OrderService orders, HttpContext http) =>
            orders.CancelItemAsync(id, request, http.Device())).AllowRoles(Till, Waiter);

        api.MapGet("/reservations", (ReservationService reservations) => reservations.GetAllAsync()).AllowRoles(Till, Waiter);
        api.MapPost("/reservations", (ReservationRequest request, ReservationService reservations) =>
            reservations.SaveAsync(null, request)).AllowRoles(Till, Waiter);
        api.MapPut("/reservations/{id:int}", (int id, ReservationRequest request, ReservationService reservations) =>
            reservations.SaveAsync(id, request)).AllowRoles(Till, Waiter);
        api.MapDelete("/reservations/{id:int}", (int id, ReservationService reservations) =>
            reservations.DeleteAsync(id)).AllowRoles(Till, Waiter);

        api.MapGet("/printing", (PrintService printing) => printing.GetStateAsync()).AllowRoles(Till, Waiter);
        api.MapPost("/orders/{id:int}/print", (int id, PrintService printing) => printing.PrintBillAsync(id)).AllowRoles(Till, Waiter);

        api.MapPost("/items/status", (ItemStatusRequest request, OrderService orders, HttpContext http) =>
            orders.SetStatusAsync(request, http.Device()));
        api.MapGet("/kitchen", (OrderService orders) => orders.GetKitchenAsync()).AllowRoles(Till, Kitchen);

        api.MapPost("/orders/{id:int}/discount", (int id, DiscountRequest request, OrderService orders) =>
            orders.SetDiscountAsync(id, request)).AllowRoles(Till);
        api.MapPost("/orders/{id:int}/payments", (int id, PaymentRequest request, OrderService orders, HttpContext http) =>
            orders.PayAsync(id, request, http.Device())).AllowRoles(Till);
        api.MapPost("/payments/{id:guid}/void", (Guid id, OrderService orders) => orders.VoidPaymentAsync(id)).AllowRoles(Till);
        api.MapPost("/orders/{id:int}/close", (int id, OrderService orders) => orders.CloseAsync(id)).AllowRoles(Till);
    }

    private static void MapAdmin(RouteGroupBuilder admin)
    {
        admin.MapPost("/setup", (SetupRequest request, BusinessService business, HttpContext http) =>
            business.SetupAsync(request, http.Device()));
        admin.MapPost("/login", async (LoginRequest request, BusinessService business, HttpContext http) =>
            new { Token = await business.LoginAsync(request, http.Device()) });
        admin.MapPost("/recover", (RecoverRequest request, BusinessService business, HttpContext http) =>
            business.RecoverAsync(request, http.Device()));
        admin.MapPost("/logout", (HttpContext http, AdminSessions sessions) => sessions.Close(http.Request.Headers[Access.AdminHeader]));

        // Bundan sonrası açık bir admin oturumu ister.
        var secure = admin.MapGroup("").RequireAdmin();

        secure.MapPost("/password", async (ChangePasswordRequest request, BusinessService business, HttpContext http) =>
            new { Token = await business.ChangePasswordAsync(request, http.Device()) });
        secure.MapGet("/reports", (string? period, DateOnly? date, ReportService reports) => reports.GetAsync(ParsePeriod(period), date));
        secure.MapGet("/reports/excel", async (string? period, DateOnly? date, ReportService reports) =>
            Results.File(await reports.GetExcelAsync(ParsePeriod(period), date), Xlsx.ContentType));
        secure.MapGet("/receipt", (PrintService printing) => printing.GetReceiptTextAsync());
        secure.MapPut("/receipt", (ReceiptTextDto request, PrintService printing) => printing.SaveReceiptTextAsync(request));
        secure.MapPut("/appearance", (AppearanceRequest request, BusinessService business) => business.SaveAppearanceAsync(request));
        secure.MapPost("/media", async (IFormFile file, MediaService media) => new { Name = await media.SaveAsync(file) })
            .DisableAntiforgery(); // Oturum çerezde değil başlıkta taşındığı için sahte form gönderimi mümkün değil.

        secure.MapPost("/categories", (CategoryRequest request, MenuService menu) => menu.SaveCategoryAsync(null, request));
        secure.MapPost("/categories/order", (ReorderRequest request, MenuService menu) => menu.ReorderCategoriesAsync(request));
        secure.MapPut("/categories/{id:int}", (int id, CategoryRequest request, MenuService menu) => menu.SaveCategoryAsync(id, request));
        secure.MapDelete("/categories/{id:int}", (int id, MenuService menu) => menu.DeleteCategoryAsync(id));
        secure.MapPost("/products", (ProductRequest request, MenuService menu) => menu.SaveProductAsync(null, request));
        secure.MapPut("/products/{id:int}", (int id, ProductRequest request, MenuService menu) => menu.SaveProductAsync(id, request));
        secure.MapDelete("/products/{id:int}", (int id, MenuService menu) => menu.DeleteProductAsync(id));
        secure.MapPost("/products/{id:int}/stock", (int id, StockRequest request, MenuService menu) => menu.ChangeStockAsync(id, request));

        secure.MapGet("/public-menu", (MenuService menu) => menu.GetPublicStateAsync());
        secure.MapPut("/public-menu", (PublicMenuDto request, MenuService menu) => menu.SetPublicStateAsync(request));
        secure.MapGet("/public-menu/qr", (string? address, DeviceService devices) => devices.CreateMenuQr(address));

        secure.MapPost("/sections", (NameRequest request, FloorService floor) => floor.SaveSectionAsync(null, request));
        secure.MapPut("/sections/{id:int}", (int id, NameRequest request, FloorService floor) => floor.SaveSectionAsync(id, request));
        secure.MapDelete("/sections/{id:int}", (int id, FloorService floor) => floor.DeleteSectionAsync(id));
        secure.MapPost("/tables", (AddTablesRequest request, FloorService floor) => floor.AddTablesAsync(request));
        secure.MapPut("/tables/{id:int}", (int id, TableRequest request, FloorService floor) => floor.UpdateTableAsync(id, request));
        secure.MapDelete("/tables/{id:int}", (int id, FloorService floor) => floor.DeleteTableAsync(id));

        secure.MapGet("/update", (UpdateChecker updates) => updates.Get());
        secure.MapGet("/network", (DeviceService devices) => devices.GetNetwork());
        secure.MapGet("/devices", (DeviceService devices) => devices.GetAllAsync());
        secure.MapPost("/devices/pairing", (PairingRequest request, DeviceService devices) => devices.CreatePairing(request));
        secure.MapDelete("/devices/{id:int}", (int id, DeviceService devices) => devices.RemoveAsync(id));

        secure.MapGet("/printers", (PrintService printing) => printing.GetPrintersAsync());
        secure.MapPut("/printers", (PrintersRequest request, PrintService printing) => printing.SelectAsync(request));
        secure.MapPost("/printers/test", (TestPrintRequest request, PrintService printing) => printing.TestAsync(request));

        secure.MapGet("/backups", (BackupService backups) => backups.GetAll());
        secure.MapPost("/backups", async (BackupService backups) => new { Name = await backups.CreateManualAsync() });
        secure.MapGet("/backups/external", (ExternalBackupService external) => external.GetAsync());
        secure.MapPut("/backups/external", (ExternalBackupRequest request, ExternalBackupService external) => external.SelectAsync(request));
        secure.MapGet("/backups/{name}", (string name, BackupService backups) =>
            Results.File(backups.PathOf(name), "application/zip", name));
        secure.MapPost(RestoreRoute + "/{name}", (string name, BackupService backups) => backups.RestoreAsync(backups.PathOf(name)));
        secure.MapPost(RestoreRoute, RestoreUploadAsync)
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(BackupService.MaxUploadBytes));
    }

    private const string RestoreRoute = "/restore";

    /// <summary>Geri yükleme, diğer isteklerin bitmesini bekler; kendisi bu kapıdan geçerse kendini beklerdi.</summary>
    public static bool BypassesGate(PathString path) => path.StartsWithSegments("/api/admin" + RestoreRoute);

    private static async Task RestoreUploadAsync(IFormFile file, BackupService backups, DataPaths paths)
    {
        using var folder = new TempFolder(paths.Root);
        var zip = Path.Combine(folder.Path, "yuklenen.zip");
        await using (var target = File.Create(zip)) await file.CopyToAsync(target);
        await backups.RestoreAsync(zip);
    }

    /// <summary>Adresteki "week" gibi küçük harfli değerleri ASP.NET kendisi çeviremez.</summary>
    private static ReportPeriod ParsePeriod(string? period) =>
        Enum.TryParse<ReportPeriod>(period ?? nameof(ReportPeriod.Day), ignoreCase: true, out var parsed)
            ? parsed : throw AppException.BadRequest("Rapor dönemi geçerli değil.");
}
