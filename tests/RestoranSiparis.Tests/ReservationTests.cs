using System.Net;
using System.Net.Http.Json;
using RestoranSiparis.Server.Data;
using RestoranSiparis.Server.Services;

namespace RestoranSiparis.Tests;

public class ReservationTests
{
    private static long In(TestRestaurant r, double hours) => r.Time.GetUtcNow().AddHours(hours).ToUnixTimeMilliseconds();
    private static Task<List<ReservationDto>> All(TestRestaurant r) => r.Till.GetOk<List<ReservationDto>>("/api/reservations");

    [Fact]
    public async Task Waiter_writes_changes_and_deletes_a_reservation()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var waiter = await r.PairAsync(DeviceRole.Waiter);
        var tables = await r.TablesAsync();
        var at = In(r, 5);

        await waiter.PostOk("/api/reservations", new ReservationRequest(tables[0].Id, at, " Ayşe ", "4 kişi"));
        var saved = Assert.Single(await All(r));
        Assert.Equal(new ReservationDto(saved.Id, tables[0].Id, tables[0].Name, at, "Ayşe", "4 kişi", false), saved);

        var response = await waiter.PutAsJsonAsync($"/api/reservations/{saved.Id}", new ReservationRequest(tables[1].Id, at + 60_000, "Ayşe", null), TestRestaurant.Json);
        Assert.True(response.IsSuccessStatusCode);
        var changed = Assert.Single(await All(r));
        Assert.Equal((tables[1].Name, at + 60_000, ""), (changed.TableName, changed.At, changed.Note));

        Assert.True((await waiter.DeleteAsync($"/api/reservations/{saved.Id}")).IsSuccessStatusCode);
        Assert.Empty(await All(r));
    }

    [Fact]
    public async Task Same_table_cannot_be_reserved_twice_around_the_same_time()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tables = await r.TablesAsync();
        await r.Till.PostOk("/api/reservations", new ReservationRequest(tables[0].Id, In(r, 5), "Ayşe", null));

        await r.Till.Post("/api/reservations", new ReservationRequest(tables[0].Id, In(r, 5.5), "Ali", null)).ShouldFail(HttpStatusCode.Conflict, "Ayşe");
        await r.Till.PostOk("/api/reservations", new ReservationRequest(tables[1].Id, In(r, 5.5), "Ali", null));
        await r.Till.PostOk("/api/reservations", new ReservationRequest(tables[0].Id, In(r, 7), "Can", null));
    }

    [Fact]
    public async Task Invalid_reservations_are_rejected()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var kitchen = await r.PairAsync(DeviceRole.Kitchen);
        var table = (await r.TablesAsync())[0].Id;

        await r.Till.Post("/api/reservations", new ReservationRequest(table, In(r, 5), " ", null)).ShouldFail(HttpStatusCode.BadRequest, "İsim");
        await r.Till.Post("/api/reservations", new ReservationRequest(table, In(r, -2), "Ayşe", null)).ShouldFail(HttpStatusCode.BadRequest, "geçti");
        await r.Till.Post("/api/reservations", new ReservationRequest(table, In(r, 24 * 400), "Ayşe", null)).ShouldFail(HttpStatusCode.BadRequest);
        await r.Till.Post("/api/reservations", new ReservationRequest(9999, In(r, 5), "Ayşe", null)).ShouldFail(HttpStatusCode.NotFound);
        await kitchen.GetAsync("/api/reservations").ShouldFail(HttpStatusCode.Forbidden);
        await r.Client().GetAsync("/api/reservations").ShouldFail(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Guest_counts_as_arrived_only_when_seated_close_to_the_time()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var tea = await r.AddProductAsync("Çay", 3000);
        var table = (await r.TablesAsync())[0].Id;
        await r.Till.PostOk("/api/reservations", new ReservationRequest(table, In(r, 3), "Ayşe", null));

        // Öğlen oturan başka bir müşteri rezervasyonu düşürmez.
        var lunch = await r.OrderAsync(table, (tea, 1));
        Assert.False(Assert.Single(await All(r)).HasArrived);
        await r.PayAsync(lunch.Id, 3000);

        r.Time.Advance(TimeSpan.FromHours(2.75));
        var dinner = await r.OrderAsync(table, (tea, 1));
        Assert.True(Assert.Single(await All(r)).HasArrived);
        await r.PayAsync(dinner.Id, 3000);
        Assert.True(Assert.Single(await All(r)).HasArrived);
    }

    [Fact]
    public async Task Reserved_table_cannot_be_deleted_and_past_reservations_are_erased()
    {
        await using var r = await TestRestaurant.OpenAsync();
        var table = (await r.TablesAsync())[0].Id;
        await r.Till.PostOk("/api/reservations", new ReservationRequest(table, In(r, 1), "Ayşe", null));
        await r.Till.DeleteAsync($"/api/admin/tables/{table}").ShouldFail(HttpStatusCode.Conflict, "rezervasyon");

        r.Time.Advance(TimeSpan.FromHours(24));
        await r.UseAsync<ReservationService>(s => s.DeletePastAsync());
        Assert.Single(await All(r));
        r.Time.Advance(TimeSpan.FromHours(2));
        await r.UseAsync<ReservationService>(s => s.DeletePastAsync());
        Assert.Empty(await All(r));
        await r.LoginAsync();
        Assert.True((await r.Till.DeleteAsync($"/api/admin/tables/{table}")).IsSuccessStatusCode);
    }
}
