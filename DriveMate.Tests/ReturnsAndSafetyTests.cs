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
/// 24-hour days and the late-return fee, the deposit refunded by itself after 3 days, no-shows,
/// the owner cancelling, and cars that need insurance before they can be booked.
/// </summary>
public class ReturnsAndSafetyTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private async Task<int> AddBooking(BookingStatus status, DateTime start, DateTime end, bool paid = true,
        DateTime? returnedAt = null, decimal lateFee = 0m)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bea = await db.Users.SingleAsync(u => u.Email == Users.OtherCustomer);
        var booking = new Booking
        {
            CustomerId = bea.Id, VehicleId = 1, Status = status, StartDate = start, EndDate = end,
            PickupLocation = "San Jose City", Destination = "Baguio",
            VehicleCost = 4000, TotalPrice = 4000, OwnerPayout = 3400, PlatformFee = 600,
            SecurityDeposit = 3000, DepositStatus = paid ? DepositStatus.Held : DepositStatus.Unpaid,
            PaymentMethod = paid ? PaymentMethod.GCash : null, IsPaid = paid,
            ReturnedAt = returnedAt, LateReturnFee = lateFee, DepositFee = paid ? 75 : 0,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking.Id;
    }

    private async Task<Booking> Load(int id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == id);
    }

    private async Task Run(Func<AppDbContext, INotifier, Task<int>> job)
    {
        using var scope = factory.Services.CreateScope();
        await job(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<INotifier>());
    }

    // ------------------------------- 24-hour days and the late fee -------------------------------

    [Theory]
    [InlineData(24, 1)]   // 8 AM to 8 AM next day: 1 day
    [InlineData(25, 2)]   // an hour more starts a second day
    [InlineData(48, 2)]
    [InlineData(5, 1)]    // a short trip is still a day
    public void A_day_is_24_hours(int hours, int days)
    {
        var start = new DateTime(2027, 1, 10, 8, 0, 0);
        Assert.Equal(days, PricingService.CalculateDays(start, start.AddHours(hours)));
    }

    [Theory]
    [InlineData(0, 0)]      // on time
    [InlineData(-60, 0)]    // early
    [InlineData(1, 200)]    // 1 minute late counts as an hour: 10% of ₱2,000
    [InlineData(180, 600)]  // 3 hours
    [InlineData(600, 2000)] // 10 hours or more is capped at a full day
    [InlineData(1500, 2200)] // 25 hours: a full day + 1 hour
    public void Late_fee_is_10_percent_of_a_day_per_started_hour(int minutesLate, decimal fee)
    {
        var start = new DateTime(2027, 1, 10, 8, 0, 0);
        var end = start.AddDays(2); // ₱4,000 for 2 days = ₱2,000 a day
        Assert.Equal(fee, PricingService.LateReturnFee(4000m, start, end, end.AddMinutes(minutesLate)));
    }

    [Fact]
    public async Task Return_records_the_time_and_the_late_fee()
    {
        // Picked up 2 days ago, due back 3 hours ago.
        var start = DateTime.Now.AddDays(-2).AddHours(-3).AddMinutes(1); // just under 3 hours late
        var id = await AddBooking(BookingStatus.Ongoing, start, start.AddDays(2));
        var maria = await factory.As(Users.Owner);

        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/bookings/{id}/trip/Return", null)).StatusCode);

        var b = await Load(id);
        Assert.Equal(BookingStatus.Completed, b.Status);
        Assert.NotNull(b.ReturnedAt);
        Assert.Equal(600m, b.LateReturnFee); // 3 started hours × ₱200

        var row = (await maria.GetFromJsonAsync<List<JsonElement>>("/api/owner/bookings"))!.Single(x => x.GetProperty("id").GetInt32() == id);
        Assert.Equal(600m, row.GetProperty("lateReturnFee").GetDecimal());
        Assert.Equal(b.ReturnedAt!.Value.AddDays(3), row.GetProperty("settleBy").GetDateTime(), TimeSpan.FromSeconds(1));
    }

    // ------------------------------- The deposit refunds itself -------------------------------

    [Fact]
    public async Task Deposit_is_refunded_automatically_3_days_after_return_keeping_only_the_late_fee()
    {
        var start = DateTime.Now.AddDays(-7);
        var late = await AddBooking(BookingStatus.Completed, start, start.AddDays(2), returnedAt: start.AddDays(2).AddHours(2), lateFee: 400);
        var recent = await AddBooking(BookingStatus.Completed, DateTime.Now.AddDays(-3), DateTime.Now.AddDays(-1), returnedAt: DateTime.Now.AddDays(-1));

        await Run((db, n) => BookingTimers.ReleaseDepositsAsync(db, n, DateTime.Now));

        var b = await Load(late);
        Assert.Equal(DepositStatus.Refunded, b.DepositStatus);
        var charge = Assert.Single(b.DepositCharges);
        Assert.Equal(DepositChargeKind.LateReturn, charge.Kind);
        Assert.Equal(400m, charge.Amount);
        Assert.Equal(400m, b.DepositDeduction);

        // Returned only a day ago: the owner still has time to check the car.
        Assert.Equal(DepositStatus.Held, (await Load(recent)).DepositStatus);
    }

    // ------------------------------- No-shows -------------------------------

    [Fact]
    public async Task Not_started_6_hours_after_pick_up_is_a_late_cancellation()
    {
        var noShow = await AddBooking(BookingStatus.Confirmed, DateTime.Now.AddHours(-7), DateTime.Now.AddDays(2));
        var stillWaiting = await AddBooking(BookingStatus.Confirmed, DateTime.Now.AddHours(-2), DateTime.Now.AddDays(2).AddHours(-2));

        await Run((db, n) => BookingTimers.MarkNoShowsAsync(db, n, DateTime.Now));

        var b = await Load(noShow);
        Assert.Equal(BookingStatus.Cancelled, b.Status);
        Assert.Equal(2000m, b.CancellationFee);         // half the rental, like any late cancellation
        Assert.Equal(DepositStatus.Refunded, b.DepositStatus);
        Assert.StartsWith("No-show", b.CancellationReason);

        Assert.Equal(BookingStatus.Confirmed, (await Load(stillWaiting)).Status);
    }

    // ------------------------------- The owner cancels -------------------------------

    [Fact]
    public async Task Owner_can_cancel_with_a_reason_and_the_customer_gets_everything_back()
    {
        var id = await AddBooking(BookingStatus.Confirmed, DateTime.Now.AddHours(5), DateTime.Now.AddDays(2));
        var maria = await factory.As(Users.Owner);
        var earnedBefore = (await maria.GetFromJsonAsync<JsonElement>("/api/owner/earnings")).GetProperty("earned").GetDecimal();
        // The owner sees what cancelling will cost: 2.5% of the ₱4,000 rental + the ₱75 deposit handling fee + ₱500.
        var row = (await maria.GetFromJsonAsync<List<JsonElement>>("/api/owner/bookings"))!.Single(x => x.GetProperty("id").GetInt32() == id);
        Assert.Equal(675m, row.GetProperty("cancelPenalty").GetDecimal());
        var url = $"/api/owner/bookings/{id}/cancel";

        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync(url, new { reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await (await factory.As(Users.OtherOwner)).PostAsJsonAsync(url, new { reason = "Not my car at all" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsJsonAsync(url, new { reason = "The car needs a repair." })).StatusCode);

        var b = await Load(id);
        Assert.Equal(BookingStatus.Cancelled, b.Status);
        Assert.Equal(0m, b.CancellationFee);
        Assert.Equal(DepositStatus.Refunded, b.DepositStatus);
        Assert.Contains("fully refunded", b.CancellationReason);
        Assert.Equal(675m, b.OwnerPenalty);

        // It comes off the owner's earnings.
        var earnings = await maria.GetFromJsonAsync<JsonElement>("/api/owner/earnings");
        Assert.Equal(earnedBefore - 675m, earnings.GetProperty("earned").GetDecimal());
        Assert.Equal(675m, earnings.GetProperty("penalties").GetDecimal());

        // Already cancelled: nothing more to do.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync(url, new { reason = "Again, just in case." })).StatusCode);
    }

    // ------------------------------- Insurance -------------------------------

    [Fact]
    public async Task A_car_without_insurance_is_hidden_and_cannot_be_booked()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Vehicles.Where(v => v.Id == 2).ExecuteUpdateAsync(s => s.SetProperty(v => v.HasInsurance, false));
        }

        var search = await factory.Anonymous().GetFromJsonAsync<JsonElement>("/api/vehicles");
        var items = search.ValueKind == JsonValueKind.Array ? search : search.GetProperty("items");
        Assert.DoesNotContain(items.EnumerateArray(), v => v.GetProperty("id").GetInt32() == 2);

        var start = DateTime.Today.AddDays(300).AddHours(8);
        var res = await (await factory.As(Users.Customer)).PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 2, start, end = start.AddDays(1), acceptAgreement = true, acceptTerms = true,
            handover = "OwnerLocation", pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(body.Contains("insurance"), body);
    }

    [Fact]
    public async Task Listing_a_car_for_rent_needs_insurance_and_its_participation_fee()
    {
        var maria = await factory.As(Users.Owner);
        object Car(bool insured, int? fee) => new
        {
            name = "Test car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
            pricePerDay = 1500, plateNumber = "INS 1001", location = "San Jose City", isAvailable = true,
            hasInsurance = insured, insuranceParticipationFee = fee,
        };

        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync("/api/owner/vehicles", Car(false, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync("/api/owner/vehicles", Car(true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await maria.PostAsJsonAsync("/api/owner/vehicles", Car(true, 3000))).StatusCode);
    }
}

/// <summary>Wrong passwords lock the account for a while.</summary>
public class LoginLockoutTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_one()
    {
        var client = factory.Anonymous();
        Task<HttpResponseMessage> Login(string password) =>
            client.PostAsJsonAsync("/api/auth/login", new { email = Users.OtherDriver, password });

        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Login("wrong-password")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login("wrong-password")).StatusCode);

        var locked = await Login(DriveMateFactory.DemoPassword);
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.Contains("15 minutes", await locked.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_right_password_resets_the_count()
    {
        var client = factory.Anonymous();
        Task<HttpResponseMessage> Login(string password) =>
            client.PostAsJsonAsync("/api/auth/login", new { email = Users.Driver, password });

        for (var i = 0; i < 4; i++) await Login("wrong-password");
        Assert.Equal(HttpStatusCode.OK, (await Login(DriveMateFactory.DemoPassword)).StatusCode);
        for (var i = 0; i < 4; i++) await Login("wrong-password");
        Assert.Equal(HttpStatusCode.OK, (await Login(DriveMateFactory.DemoPassword)).StatusCode);
    }
}

/// <summary>A factory with a low limit, so the 429 can be seen.</summary>
public class LowRateLimitFactory : DriveMateFactory
{
    protected override int AuthPerMinute => 3;
}

/// <summary>Too many login tries from one address in a minute are turned away.</summary>
public class RateLimitTests(LowRateLimitFactory factory) : IClassFixture<LowRateLimitFactory>
{
    [Fact]
    public async Task Too_many_tries_in_a_minute_get_429()
    {
        var client = factory.Anonymous();
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
            codes.Add((await client.PostAsJsonAsync("/api/auth/login", new { email = "nobody@example.com", password = "x" })).StatusCode);

        Assert.All(codes.Take(3), c => Assert.NotEqual(HttpStatusCode.TooManyRequests, c));
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[4]);
    }
}

/// <summary>An owner cancelling a booking that was never paid costs nothing (no payment fee was lost).</summary>
public class OwnerCancelUnpaidTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public async Task Cancelling_an_unpaid_booking_has_no_penalty()
    {
        int id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var bea = await db.Users.SingleAsync(u => u.Email == Users.OtherCustomer);
            var booking = new Booking
            {
                CustomerId = bea.Id, VehicleId = 1, Status = BookingStatus.Pending,
                StartDate = DateTime.Now.AddDays(9), EndDate = DateTime.Now.AddDays(10),
                PickupLocation = "San Jose City", Destination = "Baguio", VehicleCost = 2000, TotalPrice = 2000,
            };
            db.Bookings.Add(booking);
            await db.SaveChangesAsync();
            id = booking.Id;
        }
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.NoContent,
            (await maria.PostAsJsonAsync($"/api/owner/bookings/{id}/cancel", new { reason = "Car is in the shop." })).StatusCode);
        Assert.Equal(0m, (await maria.GetFromJsonAsync<JsonElement>("/api/owner/earnings")).GetProperty("penalties").GetDecimal());
    }
}
