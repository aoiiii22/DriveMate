using System.Net;
using System.Net.Http.Headers;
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
/// Trust features:
/// - Owners rate renters after a completed trip; a low average (below 3.5) becomes a safety-review warning.
/// - Weekend pricing: +10/20/30% on Friday–Sunday days, never stacked with holiday pricing (the higher one wins).
/// - Owner reply time and the Top owner badge, worked out from the owner's own bookings.
/// </summary>
public class OwnerTrustTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    // ---------------- Weekend pricing ----------------

    [Fact]
    public void Only_friday_to_sunday_days_cost_more()
    {
        var monday = new DateTime(2027, 3, 1, 8, 0, 0);
        Assert.Equal(DayOfWeek.Monday, monday.DayOfWeek);
        var q = PricingService.Quote(2000m, null, monday, monday.AddDays(7), weekendPercent: 20);
        Assert.Equal(3, q.WeekendDays);                  // Fri, Sat, Sun
        Assert.Equal(3 * 400m, q.WeekendSurcharge);
        Assert.Equal(7 * 2000m + 1200m, q.VehicleCost);

        var off = PricingService.Quote(2000m, null, monday, monday.AddDays(7));
        Assert.Equal(0m, off.WeekendSurcharge);
        Assert.Equal(7 * 2000m, off.VehicleCost);
    }

    [Theory]
    [InlineData(10, 30, 0, 3)] // weekend higher: weekend rate only
    [InlineData(30, 10, 3, 0)] // holiday higher: holiday rate only
    [InlineData(20, 20, 3, 0)] // a tie counts as holiday
    public void Holiday_and_weekend_never_stack(int holiday, int weekend, int peakDays, int weekendDays)
    {
        // Fri Dec 24 → Mon Dec 27, 2027: three days that are both peak dates and weekend days.
        var friday = new DateTime(2027, 12, 24, 8, 0, 0);
        Assert.Equal(DayOfWeek.Friday, friday.DayOfWeek);
        var q = PricingService.Quote(1000m, null, friday, friday.AddDays(3), holidayPercent: holiday, weekendPercent: weekend);
        Assert.Equal(peakDays, q.PeakDays);
        Assert.Equal(weekendDays, q.WeekendDays);
        Assert.Equal(3 * 1000m * Math.Max(holiday, weekend) / 100, q.HolidaySurcharge + q.WeekendSurcharge);
    }

    [Fact]
    public async Task Weekend_percent_is_saved_quoted_and_validated()
    {
        var owner = await factory.As(Users.Owner);
        var bad = await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(weekendPercent: 15));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var car = await Ok(await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(weekendPercent: 10)));
        Assert.Equal(10, car.GetProperty("weekendPercent").GetInt32());
        var id = car.GetProperty("id").GetInt32();

        // Its next Friday → Monday, far ahead (away from holidays).
        var start = DateTime.Today.AddDays(200).AddHours(8);
        while (start.DayOfWeek != DayOfWeek.Friday || HolidayCalendar.IsPeak(DateOnly.FromDateTime(start))) start = start.AddDays(1);
        var q = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={id}&start={start:s}&end={start.AddDays(3):s}");
        Assert.Equal(3, q.GetProperty("weekendDays").GetInt32());
        Assert.Equal(3 * 150m, q.GetProperty("weekendSurcharge").GetDecimal()); // 10% of ₱1,500
    }

    // ---------------- Owners rate renters ----------------

    [Fact]
    public async Task Owner_rates_a_renter_once_after_a_completed_trip_and_a_low_average_warns_other_owners()
    {
        var (renter, email) = await NewCustomerAsync();
        var first = await AddBookingAsync(email, BookingStatus.Completed);
        var second = await AddBookingAsync(email, BookingStatus.Completed);
        var notDone = await AddBookingAsync(email, BookingStatus.Confirmed);

        var owner = await factory.As(Users.Owner);
        var card = await OwnerCardAsync(owner, first);
        Assert.True(card.GetProperty("canRateRenter").GetBoolean());
        Assert.Equal(JsonValueKind.Null, card.GetProperty("renterAverage").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/owner/bookings/{notDone}/rate-renter", new { stars = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/owner/bookings/{first}/rate-renter", new { stars = 6 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/owner/bookings/{first}/rate-renter", new { stars = 2, comment = "Returned it late and dirty" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/owner/bookings/{first}/rate-renter", new { stars = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/owner/bookings/{second}/rate-renter", new { stars = 3 })).StatusCode);

        // Another owner can't rate someone else's trip.
        var other = await factory.As(Users.OtherOwner);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync($"/api/owner/bookings/{second}/rate-renter", new { stars = 1 })).StatusCode);

        card = await OwnerCardAsync(owner, first);
        Assert.False(card.GetProperty("canRateRenter").GetBoolean());
        Assert.Equal(2, card.GetProperty("myRenterStars").GetInt32());
        Assert.Equal(2.5, card.GetProperty("renterAverage").GetDouble());
        Assert.Equal(2, card.GetProperty("renterRatings").GetInt32());

        // The renter sees only their average.
        var mine = await renter.GetFromJsonAsync<JsonElement>("/api/bookings/renter-rating");
        Assert.Equal(2.5, mine.GetProperty("average").GetDouble());
        Assert.Equal(2, mine.GetProperty("count").GetInt32());

        // Their next request: the safety review warns (so Instant book is off) and shows the owners' notes.
        var request = await AddBookingAsync(email, BookingStatus.AwaitingApproval, daysAhead: 30);
        var review = await owner.GetFromJsonAsync<JsonElement>($"/api/owner/bookings/{request}/review");
        var check = review.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("label").GetString() == "Owner ratings");
        Assert.Equal("Warning", check.GetProperty("level").GetString());
        Assert.Contains("Returned it late and dirty", review.GetProperty("renterNotes").EnumerateArray().Select(n => n.GetProperty("comment").GetString()));
    }

    [Fact]
    public async Task A_renter_with_no_ratings_passes_the_ratings_check()
    {
        var (renter, email) = await NewCustomerAsync();
        var mine = await renter.GetFromJsonAsync<JsonElement>("/api/bookings/renter-rating");
        Assert.Equal(JsonValueKind.Null, mine.GetProperty("average").ValueKind);

        var request = await AddBookingAsync(email, BookingStatus.AwaitingApproval, daysAhead: 30);
        var review = await (await factory.As(Users.Owner)).GetFromJsonAsync<JsonElement>($"/api/owner/bookings/{request}/review");
        Assert.DoesNotContain(review.GetProperty("checks").EnumerateArray(), c => c.GetProperty("label").GetString() == "Owner ratings" && c.GetProperty("level").GetString() != "Ok");
    }

    // ---------------- Reply time and Top owner ----------------

    [Fact]
    public void Reply_labels_round_up_to_the_next_band()
    {
        Assert.Null(OwnerStats.ReplyLabel(null));
        Assert.Equal("Usually replies within an hour", OwnerStats.ReplyLabel(0.5));
        Assert.Equal("Usually replies within a few hours", OwnerStats.ReplyLabel(2.5));
        Assert.Equal("Usually replies within 12 hours", OwnerStats.ReplyLabel(8));
        Assert.Equal("Usually replies within a day", OwnerStats.ReplyLabel(20));
    }

    [Fact]
    public async Task Top_owner_needs_trips_rating_quick_replies_and_no_recent_cancellations()
    {
        // A brand-new owner with one car: no badge yet.
        var (_, ownerEmail) = await NewCustomerAsync();
        var car = await NewCarForAsync(ownerEmail);
        var stats = await StatsAsync(ownerEmail);
        Assert.False(stats.TopOwner);
        Assert.Null(stats.ReplyLabel);

        // Three completed trips, each accepted 30 minutes after the request, each reviewed 5 stars.
        var (_, renterEmail) = await NewCustomerAsync();
        for (var i = 0; i < 3; i++) await AddBookingAsync(renterEmail, BookingStatus.Completed, vehicleId: car, replyMinutes: 30, stars: 5);
        stats = await StatsAsync(ownerEmail);
        Assert.Equal(3, stats.CompletedTrips);
        Assert.Equal(5.0, stats.Rating);
        Assert.Equal("Usually replies within an hour", stats.ReplyLabel);
        Assert.True(stats.TopOwner);

        var detail = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{car}");
        Assert.True(detail.GetProperty("topOwner").GetBoolean());
        Assert.Equal("Usually replies within an hour", detail.GetProperty("ownerReplyLabel").GetString());

        // One cancellation by the owner in the last 90 days takes the badge away.
        var cancelled = await AddBookingAsync(renterEmail, BookingStatus.Cancelled, vehicleId: car, daysAhead: 10);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Bookings.Where(b => b.Id == cancelled)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.CancelledAt, DateTime.Now)
                    .SetProperty(b => b.CancellationReason, "The owner cancelled: car broke down. You have been fully refunded."));
        }
        stats = await StatsAsync(ownerEmail);
        Assert.Equal(1, stats.RecentCancellations);
        Assert.False(stats.TopOwner);
    }

    [Fact]
    public async Task Slow_replies_keep_the_top_owner_badge_away()
    {
        var (_, ownerEmail) = await NewCustomerAsync();
        var car = await NewCarForAsync(ownerEmail);
        var (_, renterEmail) = await NewCustomerAsync();
        for (var i = 0; i < 3; i++) await AddBookingAsync(renterEmail, BookingStatus.Completed, vehicleId: car, replyMinutes: 10 * 60, stars: 5);
        var stats = await StatsAsync(ownerEmail);
        Assert.Equal("Usually replies within 12 hours", stats.ReplyLabel);
        Assert.False(stats.TopOwner);
    }

    // ---------------- Helpers ----------------

    private static async Task<JsonElement> Ok(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static object Listing(int weekendPercent) => new
    {
        name = "Weekend car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
        pricePerDay = 1500, plateNumber = $"WKD {Random.Shared.Next(1000, 9999)}", location = "San Jose City", isAvailable = true,
        hasInsurance = true, insuranceParticipationFee = 3000, features = Array.Empty<string>(), holidayPercent = 0,
        weekendPercent, addOns = Array.Empty<object>(), instantBook = false,
    };

    private static async Task<JsonElement> OwnerCardAsync(HttpClient owner, int bookingId) =>
        (await owner.GetFromJsonAsync<JsonElement>("/api/owner/bookings")).EnumerateArray().Single(b => b.GetProperty("id").GetInt32() == bookingId);

    private async Task<(HttpClient Client, string Email)> NewCustomerAsync()
    {
        var email = $"trust-{Guid.NewGuid():N}@example.com";
        var res = await factory.Anonymous().PostAsJsonAsync("/api/auth/register",
            new { fullName = "Trust Tester", email, password = DriveMateFactory.DemoPassword });
        var token = (await Ok(res)).GetProperty("token").GetString();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, email);
    }

    /// <summary>A copy of the demo Vios owned by this user.</summary>
    private async Task<int> NewCarForAsync(string ownerEmail)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var car = await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == 1);
        car.Id = 0;
        car.PlateNumber = $"TOP {Random.Shared.Next(1000, 9999)}";
        car.OwnerId = (await db.Users.FirstAsync(u => u.Email == ownerEmail)).Id;
        db.Vehicles.Add(car);
        await db.SaveChangesAsync();
        return car.Id;
    }

    /// <summary>
    /// A booking saved straight into the database. Past trips (Completed) end days ago; others start daysAhead from now.
    /// replyMinutes sets when the owner accepted; stars adds the customer's review of the car.
    /// </summary>
    private async Task<int> AddBookingAsync(string customerEmail, BookingStatus status, int vehicleId = 1, int daysAhead = 0,
        int? replyMinutes = null, int? stars = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.FirstAsync(u => u.Email == customerEmail);
        var from = status == BookingStatus.Completed ? DateTime.Now.AddDays(-10) : DateTime.Now.AddDays(daysAhead);
        var q = PricingService.Quote(1800m, null, from, from.AddDays(2));
        var created = DateTime.UtcNow.AddDays(-20);
        var booking = new Booking
        {
            CustomerId = user.Id, VehicleId = vehicleId, PickupLocation = "San Jose City", Destination = "San Jose City",
            StartDate = from, EndDate = from.AddDays(2), VehicleCost = q.VehicleCost, TotalPrice = q.Total,
            OwnerPayout = q.OwnerPayout, PlatformFee = q.PlatformFee, Status = status,
            PaymentMethod = PaymentMethod.GCash, IsPaid = status is BookingStatus.Completed or BookingStatus.Confirmed,
            CreatedAt = created,
            ApprovedAt = status == BookingStatus.AwaitingApproval ? null : created.AddMinutes(replyMinutes ?? 60),
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        if (stars is { } s)
        {
            db.Reviews.Add(new Review { BookingId = booking.Id, CustomerId = user.Id, VehicleId = vehicleId, Stars = s });
            await db.SaveChangesAsync();
        }
        return booking.Id;
    }

    private async Task<OwnerStatsDto> StatsAsync(string ownerEmail)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = (await db.Users.FirstAsync(u => u.Email == ownerEmail)).Id;
        return await OwnerStats.ForOwnerAsync(db, id, DateTime.UtcNow);
    }
}
