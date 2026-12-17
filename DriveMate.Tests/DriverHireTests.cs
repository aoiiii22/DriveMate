using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using DriveMate.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DriveMate.Tests;

/// <summary>
/// Hiring a driver only, to drive the renter's own car: request → driver accepts → pay in DriveMate → start → finish
/// → DriveMate owes the driver 90%. Each test uses its own far-off dates so they don't overlap.
/// </summary>
public class DriverHireTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public void Price_is_the_daily_rate_times_days_and_DriveMate_keeps_10_percent_of_the_driver_fee()
    {
        var start = new DateTime(2027, 5, 1, 8, 0, 0);
        var q = DriverHireService.Price(1000m, start, start.AddDays(3), outOfTown: true);
        Assert.Equal(3, q.Days);
        Assert.Equal(3000m, q.DriverCost);
        Assert.Equal(PricingService.OutOfTownFeePerDay * 3, q.OutOfTownFee);
        Assert.Equal(q.DriverCost + q.OutOfTownFee, q.TotalPrice);
        Assert.Equal(300m, q.PlatformFee);
        Assert.Equal(2700m + q.OutOfTownFee, q.DriverPayout); // the out-of-town fee all goes to the driver
    }

    [Fact]
    public async Task Request_accept_pay_start_finish_then_DriveMate_owes_the_driver()
    {
        var driverId = await DriverIdAsync(Users.Driver);
        var start = DateTime.Today.AddDays(300).AddHours(8);
        var renter = await factory.As(Users.Customer);
        var driver = await factory.As(Users.Driver);

        var hire = await Ok(await renter.PostAsJsonAsync("/api/hires", Body(driverId, start, days: 2)));
        var id = hire.GetProperty("id").GetInt32();
        Assert.Equal("AwaitingApproval", hire.GetProperty("status").GetString());
        Assert.Equal("NAB 1234", hire.GetProperty("plateNumber").GetString()); // saved in capitals
        Assert.Equal(JsonValueKind.Null, hire.GetProperty("driverPhone").ValueKind);
        // The driver is told about the request (the bell on their dashboard).
        await Db(async db => Assert.True(await db.Notifications.AnyAsync(n =>
            n.Title == "New hire request" && n.UserId == db.Drivers.Where(d => d.Id == driverId).Select(d => d.UserId).First())));

        // Someone else can't see or pay it; it can't be paid before the driver says yes.
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.OtherCustomer)).GetAsync($"/api/hires/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/pay", new { method = "GCash" })).StatusCode);

        // The driver is held while the request waits: they don't show as free for car trips, and a second hire is refused.
        var free = await renter.GetFromJsonAsync<JsonElement>($"/api/drivers/available?start={start:s}&end={start.AddDays(1):s}");
        Assert.DoesNotContain(free.EnumerateArray(), d => d.GetProperty("id").GetInt32() == driverId);
        Assert.Equal(HttpStatusCode.Conflict, (await renter.PostAsJsonAsync("/api/hires", Body(driverId, start.AddDays(1), 1))).StatusCode);

        var request = (await driver.GetFromJsonAsync<JsonElement>("/api/driver/hires")).EnumerateArray().Single(h => h.GetProperty("id").GetInt32() == id);
        Assert.Equal(JsonValueKind.Null, request.GetProperty("customerPhone").ValueKind); // no phone before payment
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.OtherDriver)).PostAsync($"/api/driver/hires/{id}/accept", null)).StatusCode);
        var accepted = await Ok(await driver.PostAsync($"/api/driver/hires/{id}/accept", null));
        Assert.Equal("Pending", accepted.GetProperty("status").GetString());

        // Only online methods: DriveMate holds the money until the trip is done.
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/pay", new { method = "CashOnPickup" })).StatusCode);
        var paid = await Ok(await renter.PostAsJsonAsync($"/api/hires/{id}/pay", new { method = "GCash" }));
        Assert.Equal("Confirmed", paid.GetProperty("status").GetString());
        Assert.Matches($@"^DH\d{{6}}{id:D7}$", paid.GetProperty("paymentReference").GetString());
        Assert.NotEqual(JsonValueKind.Null, paid.GetProperty("driverPhone").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/pay", new { method = "GCash" })).StatusCode);

        // Not the start day yet: the driver can't start. Move it to today, then start and finish.
        Assert.Equal(HttpStatusCode.BadRequest, (await driver.PostAsync($"/api/driver/hires/{id}/start", null)).StatusCode);
        await Db(async db => await db.DriverHires.Where(h => h.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.StartDate, DateTime.Now.AddMinutes(-5)).SetProperty(h => h.EndDate, DateTime.Now.AddHours(8))));
        var ongoing = await Ok(await driver.PostAsync($"/api/driver/hires/{id}/start", null));
        Assert.Equal("Ongoing", ongoing.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, ongoing.GetProperty("customerPhone").ValueKind);
        Assert.Equal("Completed", (await Ok(await driver.PostAsync($"/api/driver/hires/{id}/finish", null))).GetProperty("status").GetString());

        // DriveMate now owes the driver their 90%.
        List<PayoutLine> lines = [];
        var driverUserId = "";
        await Db(async db =>
        {
            driverUserId = await db.Drivers.Where(d => d.Id == driverId).Select(d => d.UserId).FirstAsync();
            lines = await PayoutLedger.UnpaidAsync(db, driverUserId);
        });
        var line = Assert.Single(lines, l => l.HireId == id);
        Assert.Equal("Driver hire", line.Kind);
        Assert.Equal(paid.GetProperty("driverPayout").GetDecimal(), line.Amount);

        // Paying the driver out covers the hire, so it's never paid twice.
        var admin = await factory.As(Users.Admin);
        var owed = lines.Sum(l => l.Amount);
        await Ok(await admin.PostAsJsonAsync("/api/admin/payouts", new { userId = driverUserId, amount = owed, method = "GCash" }));
        await Db(async db => Assert.NotNull(await db.DriverHires.Where(h => h.Id == id).Select(h => h.DriverPayoutRecordId).FirstAsync()));
    }

    [Fact]
    public async Task Papers_must_be_confirmed_and_drivers_can_decline()
    {
        var driverId = await DriverIdAsync(Users.OtherDriver);
        var start = DateTime.Today.AddDays(320).AddHours(8);
        var renter = await factory.As(Users.Customer);

        var noPapers = await renter.PostAsJsonAsync("/api/hires", Body(driverId, start, 1, papers: false));
        Assert.Equal(HttpStatusCode.BadRequest, noPapers.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync("/api/hires", Body(driverId, DateTime.Now.AddMinutes(30), 1))).StatusCode);

        var id = (await Ok(await renter.PostAsJsonAsync("/api/hires", Body(driverId, start, 1)))).GetProperty("id").GetInt32();
        var declined = await Ok(await (await factory.As(Users.OtherDriver)).PostAsJsonAsync($"/api/driver/hires/{id}/decline", new { reason = "Out of town" }));
        Assert.Equal("Cancelled", declined.GetProperty("status").GetString());
        var mine = await renter.GetFromJsonAsync<JsonElement>($"/api/hires/{id}");
        Assert.Contains("Out of town", mine.GetProperty("cancellationReason").GetString());

        // A declined hire frees the driver again.
        Assert.Equal("AwaitingApproval", (await Ok(await renter.PostAsJsonAsync("/api/hires", Body(driverId, start, 1)))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Unanswered_and_unpaid_hires_expire_and_paid_ones_cancel_free_until_a_day_before()
    {
        var driverId = await DriverIdAsync(Users.Driver);
        var renter = await factory.As(Users.Customer);
        var driver = await factory.As(Users.Driver);
        var a = (await Ok(await renter.PostAsJsonAsync("/api/hires", Body(driverId, DateTime.Today.AddDays(340).AddHours(8), 1)))).GetProperty("id").GetInt32();
        var b = (await Ok(await renter.PostAsJsonAsync("/api/hires", Body(driverId, DateTime.Today.AddDays(342).AddHours(8), 1)))).GetProperty("id").GetInt32();
        await Ok(await driver.PostAsync($"/api/driver/hires/{b}/accept", null));

        // A: the driver never answered. B: accepted 31 minutes ago, never paid.
        await Db(async db =>
        {
            await db.DriverHires.Where(h => h.Id == a).ExecuteUpdateAsync(s => s.SetProperty(h => h.CreatedAt, DateTime.UtcNow.AddHours(-25)));
            await db.DriverHires.Where(h => h.Id == b).ExecuteUpdateAsync(s => s.SetProperty(h => h.AcceptedAt, DateTime.UtcNow.AddMinutes(-31)));
        });
        await Db(async (db, sp) => Assert.True(await DriverHireService.ExpireAsync(db, sp.GetRequiredService<INotifier>(), DateTime.UtcNow) >= 2));
        Assert.Equal("Cancelled", (await renter.GetFromJsonAsync<JsonElement>($"/api/hires/{a}")).GetProperty("status").GetString());
        Assert.Contains("30 minutes", (await renter.GetFromJsonAsync<JsonElement>($"/api/hires/{b}")).GetProperty("cancellationReason").GetString());

        // Paid and more than a day away: cancel for a full refund.
        var c = (await Ok(await renter.PostAsJsonAsync("/api/hires", Body(driverId, DateTime.Today.AddDays(344).AddHours(8), 1)))).GetProperty("id").GetInt32();
        await Ok(await driver.PostAsync($"/api/driver/hires/{c}/accept", null));
        await Ok(await renter.PostAsJsonAsync($"/api/hires/{c}/pay", new { method = "Card" }));
        var cancelled = await Ok(await renter.PostAsJsonAsync($"/api/hires/{c}/cancel", new { reason = "Plans changed" }));
        Assert.Contains("fully refunded", cancelled.GetProperty("cancellationReason").GetString());

        // Paid and starting within a day: the app says to contact support.
        var d = (await Ok(await renter.PostAsJsonAsync("/api/hires", Body(driverId, DateTime.Today.AddDays(346).AddHours(8), 1)))).GetProperty("id").GetInt32();
        await Ok(await driver.PostAsync($"/api/driver/hires/{d}/accept", null));
        var paid = await Ok(await renter.PostAsJsonAsync($"/api/hires/{d}/pay", new { method = "Maya" }));
        Assert.True(paid.GetProperty("canCancel").GetBoolean());
        await Db(async db => await db.DriverHires.Where(h => h.Id == d)
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.StartDate, DateTime.Now.AddHours(10)).SetProperty(h => h.EndDate, DateTime.Now.AddHours(20))));
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{d}/cancel", new { })).StatusCode);
    }

    // ---------------- Helpers ----------------

    private static object Body(int driverId, DateTime start, int days, bool papers = true) => new
    {
        driverId, start, end = start.AddDays(days), pickupAddress = "123 Rizal St, San Jose City", destination = "Baguio City",
        outOfTown = true, carModel = "Toyota Innova 2019", plateNumber = "nab 1234", transmission = "Manual",
        papersConfirmed = papers, notes = "Two stops on the way",
    };

    private async Task<int> DriverIdAsync(string email)
    {
        var id = 0;
        await Db(async db => id = await db.Drivers.Where(d => d.User!.Email == email).Select(d => d.Id).FirstAsync());
        return id;
    }

    private Task Db(Func<AppDbContext, Task> work) => Db((db, _) => work(db));

    private async Task Db(Func<AppDbContext, IServiceProvider, Task> work)
    {
        using var scope = factory.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider);
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
}
