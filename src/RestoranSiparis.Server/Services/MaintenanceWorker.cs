using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

/// <summary>Günlük yedeği alır, geçmiş rezervasyonları ve kullanılmayan görselleri temizler ve yedeği USB belleğe kopyalar.</summary>
public class MaintenanceWorker(IServiceScopeFactory scopes, RequestGate gate, ErrorLog errors) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await RunAsync();
            }
            catch (Exception e)
            {
                // Disk dolu gibi bir sorun sipariş almayı durdurmasın; bir sonraki turda yeniden denenir.
                errors.Write("Günlük bakım", e);
            }
        } while (await timer.WaitForNextTickAsync(stopping));
    }

    private async Task RunAsync()
    {
        using var _ = gate.Enter();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        if (!(await db.GetBusinessAsync()).SetupDone) return;
        await scope.ServiceProvider.GetRequiredService<BackupService>().EnsureDailyAsync();
        await scope.ServiceProvider.GetRequiredService<ReservationService>().DeletePastAsync();
        await scope.ServiceProvider.GetRequiredService<MediaService>().DeleteUnusedAsync(db);
        // En sonda: arızalı bir bellek diğer işleri engellemesin.
        await scope.ServiceProvider.GetRequiredService<ExternalBackupService>().CopyIfDueAsync();
    }
}
