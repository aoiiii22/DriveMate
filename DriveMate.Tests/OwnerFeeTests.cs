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
/// "Pay the owner's GCash": the customer pays the owner directly, so the owner owes DriveMate its 15% fee.
/// Late (3 days after the trip) or ₱3,000+ unpaid = the owner's cars are hidden until they pay.
/// </summary>
public class OwnerFeeTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private const int Vios = 1; // the demo owner's car

    [Fact]
    public void On_hold_when_a_fee_is_late_or_the_total_reaches_the_limit()
    {
        var now = new DateTime(2027, 1, 10, 12, 0, 0);
        OwnerFeeLine Line(DateTime end, decimal amount, string? reference = null) =>
            new(1, "o", "Owner", null, "Car", end, OwnerFees.DueBy(end), amount, reference, null);

        Assert.False(OwnerFees.IsOnHold([Line(now.AddDays(-2), 500)], now));             // due in 1 day
        Assert.True(OwnerFees.IsOnHold([Line(now.AddDays(-4), 500)], now));              // 1 day late
        Assert.True(OwnerFees.IsOnHold([Line(now, 2000), Line(now, 1000)], now));        // ₱3,000 owed
        Assert.False(OwnerFees.IsOnHold([Line(now.AddDays(-4), 500, "REF123")], now));   // reference sent, being checked
    }

    [Fact]
    public async Task Paying_the_owners_gcash_is_for_self_drive_only()
    {
        var id = await AddBooking(withDriver: true, BookingStatus.Pending);
        var mark = await factory.As(Users.Customer);
        var res = await mark.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method = "OwnerGCash" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Owner_gcash_booking_shows_the_number_and_the_owner_owes_the_fee_until_an_admin_confirms()
    {
        var id = await AddBooking(withDriver: false, BookingStatus.Pending);
        var mark = await factory.As(Users.Customer);
        var paid = await (await mark.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method = "OwnerGCash" }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Confirmed", paid.GetProperty("status").GetString());
        Assert.False(paid.GetProperty("isPaid").GetBoolean());
        Assert.False(string.IsNullOrEmpty(paid.GetProperty("ownerGCash").GetString())); // the owner's number, to send the money to

        // Nothing is owed until the customer actually picks up the car (and pays the owner).
        var owner = await factory.As(Users.Owner);
        Assert.Empty((await Fees(owner)).GetProperty("fees").EnumerateArray());

        // The trip happened: now the owner owes DriveMate's fee, and it isn't in the owner's payouts (they already have the money).
        var fee = await SetStatus(id, BookingStatus.Completed, DateTime.Now.AddDays(-1));
        var mine = await Fees(owner);
        Assert.Equal(fee, mine.GetProperty("owed").GetDecimal());
        Assert.False(mine.GetProperty("onHold").GetBoolean());
        var payouts = await owner.GetStringAsync("/api/payouts/mine");
        Assert.DoesNotContain($"\"bookingId\":{id},", payouts);

        // The owner sends the reference; the admin rejects it once, then confirms the second one.
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/owner/fees/{id}/pay", new { reference = "GC-111" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/owner/fees/{id}/pay", new { reference = "GC-222" })).StatusCode);
        var admin = await factory.As(Users.Admin);
        Assert.Contains("GC-111", await admin.GetStringAsync("/api/admin/owner-fees"));
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsJsonAsync($"/api/admin/owner-fees/{id}/reject", new { reason = "No transfer found." })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/owner/fees/{id}/pay", new { reference = "GC-333" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/admin/owner-fees/{id}/confirm", null)).StatusCode);
        Assert.Empty((await Fees(owner)).GetProperty("fees").EnumerateArray());
    }

    [Fact]
    public async Task Late_fee_hides_the_owners_cars_and_blocks_new_bookings_until_paid()
    {
        var id = await AddBooking(withDriver: false, BookingStatus.Completed, method: PaymentMethod.OwnerGCash, daysAgo: 10);
        try
        {
            var owner = await factory.As(Users.Owner);
            Assert.True((await Fees(owner)).GetProperty("onHold").GetBoolean());

            var search = await factory.Anonymous().GetFromJsonAsync<JsonElement>("/api/vehicles");
            Assert.DoesNotContain(search.EnumerateArray(), v => v.GetProperty("id").GetInt32() == Vios);

            var mark = await factory.As(Users.Customer);
            var start = DateTime.Today.AddDays(700).AddHours(8);
            var res = await mark.PostAsJsonAsync("/api/bookings", new
            {
                vehicleId = Vios, withDriver = false, start, end = start.AddDays(1),
                acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
                pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "nueva-ecija/san-jose-city",
            });
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        }
        finally
        {
            // Paid: the cars show again (and other tests see the normal search).
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Bookings.Where(b => b.Id == id).ExecuteUpdateAsync(s => s.SetProperty(b => b.OwnerFeePaidAt, DateTime.UtcNow));
        }
        var after = await factory.Anonymous().GetFromJsonAsync<JsonElement>("/api/vehicles");
        Assert.Contains(after.EnumerateArray(), v => v.GetProperty("id").GetInt32() == Vios);
    }

    private static async Task<JsonElement> Fees(HttpClient owner) => await owner.GetFromJsonAsync<JsonElement>("/api/owner/fees");

    /// <summary>A booking for the demo customer on the Vios, straight in the database (far in the future unless daysAgo is given).</summary>
    private async Task<int> AddBooking(bool withDriver, BookingStatus status, PaymentMethod? method = null, int? daysAgo = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = await db.Users.FirstAsync(u => u.Email == Users.Customer);
        var start = daysAgo is { } d ? DateTime.Today.AddDays(-d).AddHours(8) : DateTime.Today.AddDays(800 + Random.Shared.Next(100) * 3).AddHours(8);
        var q = PricingService.Quote(1800m, withDriver ? 500m : null, start, start.AddDays(1));
        var b = new Booking
        {
            CustomerId = customer.Id, VehicleId = Vios, DriverId = withDriver ? 1 : null, WithDriver = withDriver,
            PickupLocation = "San Jose City", Destination = "San Jose City", StartDate = start, EndDate = start.AddDays(1),
            VehicleCost = q.VehicleCost, DriverCost = q.DriverCost, TotalPrice = q.Total,
            OwnerPayout = q.OwnerPayout, DriverPayout = q.DriverPayout, PlatformFee = q.PlatformFee,
            Status = status, PaymentMethod = method, ApprovedAt = DateTime.UtcNow,
        };
        db.Bookings.Add(b);
        await db.SaveChangesAsync();
        return b.Id;
    }

    /// <summary>Moves a booking to a status (the trip happened) and returns DriveMate's fee on it.</summary>
    private async Task<decimal> SetStatus(int id, BookingStatus status, DateTime end)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var b = await db.Bookings.FirstAsync(x => x.Id == id);
        b.Status = status;
        b.StartDate = end.AddDays(-1);
        b.EndDate = end;
        await db.SaveChangesAsync();
        return b.PlatformFee;
    }
}
