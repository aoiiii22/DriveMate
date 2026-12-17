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
/// Trip extensions: during the trip the customer asks for more days, the owner (and driver) accept,
/// then the customer pays online and the return time moves. Each test uses its own new car, so the
/// "is the car free after the trip?" check only sees this test's bookings.
/// </summary>
public class TripExtensionTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public void Extra_days_cost_the_bookings_own_daily_rates_with_the_weekly_discount_when_reached()
    {
        var start = new DateTime(2027, 3, 1, 8, 0, 0);
        var twoDays = new Booking { StartDate = start, EndDate = start.AddDays(2), VehicleCost = 3600, DriverCost = 1600, OutOfTownFee = 1000 };
        var e = TripExtensionService.Price(twoDays, 1);
        Assert.Equal(1800 + 800 + 500, e.Total);
        Assert.Equal(PricingService.Payout(1800), e.OwnerPayout);
        Assert.Equal(PricingService.DriverPayout(800) + 500, e.DriverPayout);
        Assert.Equal(start.AddDays(3), e.NewEndDate);

        var sixDays = new Booking { StartDate = start, EndDate = start.AddDays(6), VehicleCost = 6 * 1800 };
        Assert.Equal(1800 * 0.9m, TripExtensionService.Price(sixDays, 1).Total); // the trip reaches 7 days: 10% off the extra day
    }

    [Fact]
    public async Task Self_drive_extension_needs_the_owner_then_online_payment_and_moves_the_return_time()
    {
        var car = await NewCarAsync();
        var id = await AddTripAsync(car, PaymentMethod.CashOnPickup);
        var mark = await factory.As(Users.Customer);
        var before = await Booking(mark, id);
        Assert.True(before.GetProperty("canExtend").GetBoolean());

        var asked = await Ok(await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions", new { days = 2 }));
        var ext = asked.GetProperty("extension");
        Assert.Equal("AwaitingOwner", ext.GetProperty("status").GetString());
        Assert.False(asked.GetProperty("canExtend").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions", new { days = 1 })).StatusCode);
        var extId = ext.GetProperty("id").GetInt32();

        // Can't pay before the owner says yes; then only online methods are allowed.
        Assert.Equal(HttpStatusCode.BadRequest, (await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions/{extId}/pay", new { method = "GCash" })).StatusCode);
        var owner = await factory.As(Users.Owner);
        await Ok(await owner.PostAsync($"/api/owner/extensions/{extId}/accept", null));
        Assert.Equal(HttpStatusCode.BadRequest,
            (await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions/{extId}/pay", new { method = "CashOnPickup" })).StatusCode);

        var paid = await Ok(await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions/{extId}/pay", new { method = "GCash" }));
        var total = ext.GetProperty("total").GetDecimal();
        Assert.Equal("Paid", paid.GetProperty("extension").GetProperty("status").GetString());
        Assert.Equal(before.GetProperty("endDate").GetDateTime().AddDays(2), paid.GetProperty("endDate").GetDateTime());
        Assert.Equal(before.GetProperty("totalPrice").GetDecimal() + total, paid.GetProperty("totalPrice").GetDecimal());
        Assert.Equal(total, paid.GetProperty("extensionsPaid").GetDecimal());

        // A cash trip: the owner collected the trip money, but DriveMate pays out the online extension after the trip.
        await SetCompletedAsync(id);
        var lines = (await owner.GetFromJsonAsync<JsonElement>("/api/payouts/mine")).GetProperty("lines").EnumerateArray()
            .Where(l => l.GetProperty("bookingId").GetInt32() == id).ToList();
        Assert.Single(lines);
        Assert.Equal("Trip extension", lines[0].GetProperty("kind").GetString());
        Assert.Equal(ext.GetProperty("ownerPayout").GetDecimal(), lines[0].GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Driver_trips_need_the_driver_too_and_a_decline_lets_the_customer_ask_again()
    {
        var car = await NewCarAsync();
        var (driverId, driverEmail) = await FreeDriverAsync();
        var id = await AddTripAsync(car, PaymentMethod.GCash, driverId);
        var mark = await factory.As(Users.Customer);
        var extId = (await Ok(await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions", new { days = 1 })))
            .GetProperty("extension").GetProperty("id").GetInt32();

        var owner = await factory.As(Users.Owner);
        var afterOwner = await Ok(await owner.PostAsync($"/api/owner/extensions/{extId}/accept", null));
        Assert.Equal("AwaitingDriver", afterOwner.GetProperty("status").GetString());

        var driver = await factory.As(driverEmail);
        var declined = await Ok(await driver.PostAsJsonAsync($"/api/driver/extensions/{extId}/decline", new { reason = "Family event" }));
        Assert.Equal("Declined", declined.GetProperty("status").GetString());

        var again = await Booking(mark, id);
        Assert.Equal("Family event", again.GetProperty("extension").GetProperty("declineReason").GetString());
        Assert.True(again.GetProperty("canExtend").GetBoolean());
    }

    [Fact]
    public async Task Cant_extend_into_the_next_booking_or_before_the_trip_starts()
    {
        var car = await NewCarAsync();
        var id = await AddTripAsync(car, PaymentMethod.GCash);
        var end = await EndOfAsync(id);
        await AddTripAsync(car, PaymentMethod.GCash, start: end.AddDays(1), status: BookingStatus.Confirmed); // someone else, a day later
        var mark = await factory.As(Users.Customer);
        Assert.Equal(HttpStatusCode.Conflict, (await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions", new { days = 3 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions", new { days = 1 })).StatusCode);

        var notStarted = await AddTripAsync(await NewCarAsync(), PaymentMethod.GCash, start: DateTime.Today.AddDays(30).AddHours(8), status: BookingStatus.Confirmed);
        Assert.Equal(HttpStatusCode.BadRequest, (await mark.PostAsJsonAsync($"/api/bookings/{notStarted}/extensions", new { days = 1 })).StatusCode);
    }

    [Fact]
    public async Task Unanswered_requests_expire()
    {
        var id = await AddTripAsync(await NewCarAsync(), PaymentMethod.GCash);
        var mark = await factory.As(Users.Customer);
        var extId = (await Ok(await mark.PostAsJsonAsync($"/api/bookings/{id}/extensions", new { days = 1 })))
            .GetProperty("extension").GetProperty("id").GetInt32();

        using (var scope = factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await TripExtensionService.ExpireAsync(sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<INotifier>(), DateTime.UtcNow.AddHours(4));
        }
        var owner = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/owner/extensions/{extId}/accept", null)).StatusCode);
        Assert.Equal("Expired", (await Booking(mark, id)).GetProperty("extension").GetProperty("status").GetString());
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> Booking(HttpClient customer, int id) =>
        await customer.GetFromJsonAsync<JsonElement>($"/api/bookings/{id}");

    /// <summary>A copy of the demo owner's Vios with its own plate, so nothing else is booked on it.</summary>
    private async Task<int> NewCarAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var car = await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == 1);
        car.Id = 0;
        car.PlateNumber = $"EXT {Random.Shared.Next(1000, 9999)}";
        db.Vehicles.Add(car);
        await db.SaveChangesAsync();
        return car.Id;
    }

    /// <summary>A demo driver free for this test's trip and its 1-day extension (the next 3 days).</summary>
    private async Task<(int Id, string Email)> FreeDriverAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var busy = db.Bookings.ActiveOverlapping(DateTime.Now.AddHours(-2), DateTime.Now.AddDays(3)).Where(b => b.DriverId != null).Select(b => b.DriverId);
        var d = await db.Drivers.Where(d => (d.User!.Email == Users.Driver || d.User.Email == Users.OtherDriver) && !busy.Contains(d.Id))
            .Select(d => new { d.Id, d.User!.Email }).FirstAsync();
        return (d.Id, d.Email!);
    }

    /// <summary>The demo customer's 2-day trip on this car: by default under way now (started an hour ago).</summary>
    private async Task<int> AddTripAsync(int carId, PaymentMethod method, int? driverId = null, DateTime? start = null,
        BookingStatus status = BookingStatus.Ongoing)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = await db.Users.FirstAsync(u => u.Email == Users.Customer);
        var from = start ?? DateTime.Now.AddHours(-1);
        var q = PricingService.Quote(1800m, driverId is null ? null : 800m, from, from.AddDays(2));
        var b = new Booking
        {
            CustomerId = customer.Id, VehicleId = carId, DriverId = driverId, WithDriver = driverId is not null,
            DriverAcceptedAt = driverId is null ? null : DateTime.UtcNow,
            PickupLocation = "San Jose City", Destination = "San Jose City", StartDate = from, EndDate = from.AddDays(2),
            VehicleCost = q.VehicleCost, DriverCost = q.DriverCost, TotalPrice = q.Total,
            OwnerPayout = q.OwnerPayout, DriverPayout = q.DriverPayout, PlatformFee = q.PlatformFee,
            Status = status, PaymentMethod = method, IsPaid = method != PaymentMethod.CashOnPickup, ApprovedAt = DateTime.UtcNow,
        };
        db.Bookings.Add(b);
        await db.SaveChangesAsync();
        return b.Id;
    }

    private async Task<DateTime> EndOfAsync(int id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Bookings.Where(b => b.Id == id).Select(b => b.EndDate).FirstAsync();
    }

    private async Task SetCompletedAsync(int id)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Bookings.Where(b => b.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingStatus.Completed));
    }
}
