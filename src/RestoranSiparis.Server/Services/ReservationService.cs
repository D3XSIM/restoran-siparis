using Microsoft.EntityFrameworkCore;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Infrastructure;

namespace RestoranSiparis.Server.Services;

public record ReservationRequest(int TableId, long At, string? Name, string? Note);

/// <param name="HasArrived">Saatine yakın masaya hesap açılmışsa misafir gelmiş sayılır; masada artık "Rezerve" yazmaz.</param>
public record ReservationDto(int Id, int TableId, string TableName, long At, string Name, string Note, bool HasArrived);

public class ReservationService(AppDb db, LiveNotifier live, TimeProvider time)
{
    private const long Minute = 60_000, Hour = 60 * Minute, Day = 24 * Hour;
    /// <summary>Misafir bu kadar erken oturabilir.</summary>
    private const long EarlyArrival = 30 * Minute;
    /// <summary>Aynı masaya bundan yakın iki rezervasyon yazılamaz.</summary>
    private const long MinGap = Hour;

    private long Now => time.GetUtcNow().ToUnixTimeMilliseconds();

    public Task<List<ReservationDto>> GetAllAsync() =>
        db.Reservations.Where(r => !r.Table.IsDeleted).OrderBy(r => r.At).ThenBy(r => r.Id)
            .Select(r => new ReservationDto(r.Id, r.TableId, r.Table.Name, r.At, r.Name, r.Note,
                db.Orders.Any(o => o.TableId == r.TableId && o.OpenedAt >= r.At - EarlyArrival)))
            .ToListAsync();

    public async Task SaveAsync(int? id, ReservationRequest request)
    {
        var name = Guard.Text(request.Name, "İsim", 60);
        var note = Guard.OptionalText(request.Note, "Not", 200);
        if (request.At < Now - Hour) throw AppException.BadRequest("Bu saat geçti. Daha ileri bir saat seçin.");
        if (request.At > Now + 366 * Day) throw AppException.BadRequest("En fazla bir yıl sonrasına rezervasyon yazılabilir.");

        await db.InTransactionAsync(async () =>
        {
            var table = await db.Tables.FirstOrDefaultAsync(t => t.Id == request.TableId && !t.IsDeleted)
                ?? throw AppException.NotFound("Masa bulunamadı.");
            var near = await db.Reservations.FirstOrDefaultAsync(r =>
                r.Id != id && r.TableId == table.Id && r.At > request.At - MinGap && r.At < request.At + MinGap);
            if (near is not null)
            {
                var at = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(near.At), time.LocalTimeZone);
                throw AppException.Conflict($"{table.Name} saat {at:HH:mm} için {near.Name} adına ayrılmış.");
            }

            var reservation = id is null ? db.Reservations.Add(new Reservation()).Entity
                : await db.Reservations.FindAsync(id) ?? throw AppException.NotFound("Rezervasyon bulunamadı. Silinmiş olabilir.");
            reservation.TableId = table.Id;
            reservation.At = request.At;
            reservation.Name = name;
            reservation.Note = note;
            await db.SaveChangesAsync();
        });
        await live.ChangedAsync(Topics.Tables);
    }

    public async Task DeleteAsync(int id)
    {
        await db.Reservations.Where(r => r.Id == id).ExecuteDeleteAsync();
        await live.ChangedAsync(Topics.Tables);
    }

    /// <summary>Müşteri bilgisi gereğinden uzun tutulmaz.</summary>
    public Task DeletePastAsync() => db.Reservations.Where(r => r.At < Now - Day).ExecuteDeleteAsync();
}
