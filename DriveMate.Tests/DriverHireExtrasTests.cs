using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Data;
using DriveMate.Server.Services;
using DriveMate.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DriveMate.Tests;

/// <summary>Driver hires, part 2: the renter–driver chat, rating the driver, and the admin's list and cancel.</summary>
public class DriverHireExtrasTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public async Task Renter_and_driver_chat_with_unread_counts_and_seen_others_cannot_read_it()
    {
        var driverId = await DriverIdAsync(Users.Driver);
        var renter = await factory.As(Users.Customer);
        var driver = await factory.As(Users.Driver);
        var id = await RequestAsync(renter, driverId, DateTime.Today.AddDays(400).AddHours(8));

        // The chat is open from the request, so the renter can ask before the driver answers.
        var sent = await Ok(await renter.PostAsJsonAsync($"/api/hires/{id}/messages", new { body = "Hi! Is the car OK with manual?" }));
        Assert.Equal("Renter", sent.GetProperty("senderRole").GetString());
        Assert.False(sent.GetProperty("seen").GetBoolean());

        // The driver sees 1 unread on the hire; opening the chat marks it read.
        var mine = await driver.GetFromJsonAsync<JsonElement>("/api/driver/hires");
        Assert.Equal(1, mine.EnumerateArray().First(h => h.GetProperty("id").GetInt32() == id).GetProperty("unreadMessages").GetInt32());
        var thread = await driver.GetFromJsonAsync<JsonElement>($"/api/hires/{id}/messages");
        Assert.Equal("Hi! Is the car OK with manual?", Assert.Single(thread.EnumerateArray()).GetProperty("body").GetString());
        mine = await driver.GetFromJsonAsync<JsonElement>("/api/driver/hires");
        Assert.Equal(0, mine.EnumerateArray().First(h => h.GetProperty("id").GetInt32() == id).GetProperty("unreadMessages").GetInt32());

        // The driver replies; the renter's message now shows "Seen".
        await Ok(await driver.PostAsJsonAsync($"/api/hires/{id}/messages", new { body = "Yes, I drive manual." }));
        var renterThread = await renter.GetFromJsonAsync<JsonElement>($"/api/hires/{id}/messages");
        Assert.Equal(2, renterThread.GetArrayLength());
        Assert.True(renterThread[0].GetProperty("seen").GetBoolean());
        Assert.Equal("Driver", renterThread[1].GetProperty("senderRole").GetString());

        // Nobody else can read or write it; the admin can read it.
        foreach (var other in new[] { Users.OtherCustomer, Users.OtherDriver, Users.Owner })
        {
            var c = await factory.As(other);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/hires/{id}/messages")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync($"/api/hires/{id}/messages", new { body = "hey" })).StatusCode);
        }
        var admin = await factory.As(Users.Admin);
        Assert.Equal(2, (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/hires/{id}/messages")).GetArrayLength());

        // Once cancelled the chat is closed for new messages (still readable).
        await Ok(await renter.PostAsJsonAsync($"/api/hires/{id}/cancel", new { reason = "plans changed" }));
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/messages", new { body = "sorry" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await renter.GetAsync($"/api/hires/{id}/messages")).StatusCode);
    }

    [Fact]
    public async Task Renter_rates_the_driver_once_after_the_trip_and_it_counts_on_the_profile()
    {
        var driverId = await DriverIdAsync(Users.OtherDriver);
        var renter = await factory.As(Users.Customer);
        var driver = await factory.As(Users.OtherDriver);
        var before = await renter.GetFromJsonAsync<JsonElement>($"/api/drivers/{driverId}/profile");

        var id = await RequestAsync(renter, driverId, DateTime.Today.AddDays(410).AddHours(8));
        await Ok(await driver.PostAsync($"/api/driver/hires/{id}/accept", null));
        await Ok(await renter.PostAsJsonAsync($"/api/hires/{id}/pay", new { method = "Maya" }));

        // Not done yet: no rating.
        Assert.False((await renter.GetFromJsonAsync<JsonElement>($"/api/hires/{id}")).GetProperty("canRate").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/rate", new { stars = 5 })).StatusCode);

        await Db(async db => await db.DriverHires.Where(h => h.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.StartDate, DateTime.Now.AddMinutes(-5)).SetProperty(h => h.EndDate, DateTime.Now.AddHours(8))));
        await Ok(await driver.PostAsync($"/api/driver/hires/{id}/start", null));
        await Ok(await driver.PostAsync($"/api/driver/hires/{id}/finish", null));
        Assert.True((await renter.GetFromJsonAsync<JsonElement>($"/api/hires/{id}")).GetProperty("canRate").GetBoolean());

        // Stars must be 1–5; someone else can't rate it.
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/rate", new { stars = 6 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.OtherCustomer)).PostAsJsonAsync($"/api/hires/{id}/rate", new { stars = 1 })).StatusCode);

        var rated = await Ok(await renter.PostAsJsonAsync($"/api/hires/{id}/rate", new { stars = 4, comment = "Careful driver, on time." }));
        Assert.Equal(4, rated.GetProperty("driverStars").GetInt32());
        Assert.False(rated.GetProperty("canRate").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/rate", new { stars = 5 })).StatusCode);

        // The driver's profile counts it: one more rating, one more trip, and the comment at the top.
        var after = await renter.GetFromJsonAsync<JsonElement>($"/api/drivers/{driverId}/profile");
        Assert.Equal(before.GetProperty("ratingCount").GetInt32() + 1, after.GetProperty("ratingCount").GetInt32());
        Assert.Equal(before.GetProperty("tripsCompleted").GetInt32() + 1, after.GetProperty("tripsCompleted").GetInt32());
        Assert.Equal(before.GetProperty("starCounts")[3].GetInt32() + 1, after.GetProperty("starCounts")[3].GetInt32());
        var top = after.GetProperty("reviews")[0];
        Assert.Equal("Careful driver, on time.", top.GetProperty("comment").GetString());
        Assert.Equal(4, top.GetProperty("stars").GetInt32());
    }

    [Fact]
    public async Task Admin_lists_hires_and_cancels_a_paid_one_with_a_full_refund()
    {
        var driverId = await DriverIdAsync(Users.Driver);
        var renter = await factory.As(Users.Customer);
        var driver = await factory.As(Users.Driver);
        var admin = await factory.As(Users.Admin);

        // Paid and starting in less than 24 hours: the renter can't cancel it themselves any more.
        var id = await RequestAsync(renter, driverId, DateTime.Today.AddDays(420).AddHours(8));
        await Ok(await driver.PostAsync($"/api/driver/hires/{id}/accept", null));
        await Ok(await renter.PostAsJsonAsync($"/api/hires/{id}/pay", new { method = "GCash" }));
        await Db(async db => await db.DriverHires.Where(h => h.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.StartDate, DateTime.Now.AddHours(10)).SetProperty(h => h.EndDate, DateTime.Now.AddHours(30))));
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/hires/{id}/cancel", new { })).StatusCode);

        // Only admins see the list; it shows both phones, and filters by status.
        Assert.Equal(HttpStatusCode.Forbidden, (await renter.GetAsync("/api/admin/hires")).StatusCode);
        var confirmed = await admin.GetFromJsonAsync<JsonElement>("/api/admin/hires?status=Confirmed");
        var row = confirmed.EnumerateArray().Single(h => h.GetProperty("id").GetInt32() == id);
        Assert.NotEqual(JsonValueKind.Null, row.GetProperty("customerPhone").ValueKind);
        Assert.All(confirmed.EnumerateArray(), h => Assert.Equal("Confirmed", h.GetProperty("status").GetString()));

        // A reason is required; then it's cancelled, refunded, logged, and both sides are told.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/hires/{id}/cancel", new { reason = "" })).StatusCode);
        var cancelled = await Ok(await admin.PostAsJsonAsync($"/api/admin/hires/{id}/cancel", new { reason = "Renter's car broke down" }));
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.Contains("fully refunded", cancelled.GetProperty("cancellationReason").GetString());
        await Db(async db =>
        {
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Action == "HireCancelled" && a.Details!.StartsWith($"H{id} ")));
            var driverUser = await db.Drivers.Where(d => d.Id == driverId).Select(d => d.UserId).FirstAsync();
            Assert.True(await db.Notifications.AnyAsync(n => n.UserId == driverUser && n.Title == "Driver hire cancelled"));
        });

        // Can't cancel twice; the hire no longer holds the driver on those dates.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/hires/{id}/cancel", new { reason = "again please" })).StatusCode);
        await Db(async db => Assert.False(await db.DriverHires.ActiveOverlapping(DateTime.Now.AddHours(10), DateTime.Now.AddHours(30)).AnyAsync(h => h.Id == id)));
    }

    private async Task<int> RequestAsync(HttpClient renter, int driverId, DateTime start) =>
        (await Ok(await renter.PostAsJsonAsync("/api/hires", new
        {
            driverId, start, end = start.AddDays(1), pickupAddress = "123 Rizal St, San Jose City", destination = "Cabanatuan City",
            outOfTown = false, carModel = "Toyota Innova 2019", plateNumber = "NAB 1234", transmission = "Manual", papersConfirmed = true,
        }))).GetProperty("id").GetInt32();

    private async Task<int> DriverIdAsync(string email)
    {
        var id = 0;
        await Db(async db => id = await db.Drivers.Where(d => d.User!.Email == email).Select(d => d.Id).FirstAsync());
        return id;
    }

    private async Task Db(Func<AppDbContext, Task> work)
    {
        using var scope = factory.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
}
