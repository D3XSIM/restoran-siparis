using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <summary>
/// Bekleyen mutfak fişlerini yazdırır. Fişler siparişle aynı işlemde kaydedildiği için yazıcı arızası siparişi durdurmaz,
/// program kapanıp açılsa da fiş kaybolmaz.
/// </summary>
public class KitchenPrintWorker(IServiceScopeFactory scopes, IReceiptPrinter printer, RequestGate gate, LiveNotifier live, ErrorLog errors, TimeProvider time)
    : BackgroundService
{
    /// <summary>Uzun bir arızadan sonra çoktan çıkmış yemeklerin fişi basılmasın.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim _wake = new(0);
    private readonly SemaphoreSlim _running = new(1);

    /// <summary>Boş değilse mutfağa fiş çıkmıyor olabilir.</summary>
    public string? Problem { get; private set; }

    public void Wake() => _wake.Release();

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        while (true)
        {
            try
            {
                await RunAsync();
            }
            catch (AppException)
            {
                // Yedek geri yükleniyor; bir sonraki turda yeniden denenir.
            }
            catch (Exception e)
            {
                errors.Write("Mutfak fişi", e);
            }
            await _wake.WaitAsync(Interval, stopping);
        }
    }

    public async Task RunAsync()
    {
        await _running.WaitAsync();
        try
        {
            var problem = await PrintWaitingAsync();
            if (problem == Problem) return;
            Problem = problem;
            await live.ChangedAsync(Topics.Printing);
        }
        finally
        {
            _running.Release();
        }
    }

    private async Task<string?> PrintWaitingAsync()
    {
        using var _ = gate.Enter();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        if ((await db.GetBusinessAsync()).KitchenPrinter is not { } name) return null;

        var oldest = (time.GetUtcNow() - MaxAge).ToUnixTimeMilliseconds();
        await db.PrintJobs.Where(j => j.CreatedAt < oldest).ExecuteDeleteAsync();
        while (await db.PrintJobs.AsNoTracking().OrderBy(j => j.CreatedAt).FirstOrDefaultAsync() is { } job)
        {
            try
            {
                await Task.Run(() => printer.Print(name, job.Receipt));
            }
            catch (Exception e)
            {
                if (Problem is null) errors.Write($"Mutfak fişi, {name}", e);
                return "Yazıcıya ulaşılamıyor";
            }
            await db.PrintJobs.Where(j => j.Id == job.Id).ExecuteDeleteAsync();
        }
        return await Task.Run(() => printer.FindProblem(name));
    }
}
