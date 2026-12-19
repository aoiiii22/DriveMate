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
/// - Car trip rules: shortest/longest trip and advance notice, enforced in quotes, bookings and search.
/// - Papers: expired registration or insurance hides the car, blocks bookings, and reminders go out once per stage.
/// - Early-bird and last-minute deals: off the car cost, never both.
/// - Damage claims: owner files, renter accepts/disputes, admin decides; deposit first, the rest paid online to the owner.
/// </summary>
public class TripRulesDealsClaimsTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    // ---------------- Trip rules ----------------

    [Fact]
    public void Trip_rules_check_length_and_notice()
    {
        var now = new DateTime(2027, 5, 1, 8, 0, 0);
        var start = now.AddDays(3);
        Assert.Null(TripRules.Problem(2, 14, 12, start, start.AddDays(2), now));
        Assert.Contains("at least 2 days", TripRules.Problem(2, 14, 0, start, start.AddDays(1), now));
        Assert.Contains("at most 14 days", TripRules.Problem(1, 14, 0, start, start.AddDays(15), now));
        Assert.Contains("12 hours", TripRules.Problem(1, null, 12, now.AddHours(6), now.AddDays(1), now));
        Assert.Null(TripRules.ExtensionProblem(null, start, start.AddDays(60)));
        Assert.NotNull(TripRules.ExtensionProblem(5, start, start.AddDays(6)));
    }

    [Fact]
    public async Task Rules_are_validated_and_enforced_in_quote_booking_and_search()
    {
        var owner = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(minDays: 5, maxDays: 3))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(noticeHours: 7))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(earlyBird: 20))).StatusCode);

        var car = await Ok(await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(minDays: 3, maxDays: 10, noticeHours: 24)));
        var id = car.GetProperty("id").GetInt32();
        Assert.Equal(3, car.GetProperty("minDays").GetInt32());
        Assert.Equal(10, car.GetProperty("maxDays").GetInt32());

        var start = DateTime.Today.AddDays(300).AddHours(8);
        var shortQuote = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={id}&start={start:s}&end={start.AddDays(2):s}");
        Assert.Contains("at least 3 days", shortQuote.GetProperty("ruleProblem").GetString());
        var okQuote = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={id}&start={start:s}&end={start.AddDays(3):s}");
        Assert.Equal(JsonValueKind.Null, okQuote.GetProperty("ruleProblem").ValueKind);

        var customer = await factory.As(Users.Customer);
        var refused = await customer.PostAsJsonAsync("/api/bookings", Request(id, start, days: 2));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("at least 3 days", await refused.Content.ReadAsStringAsync());
        var tooSoon = DateTime.Now.AddHours(5);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.PostAsJsonAsync("/api/bookings", Request(id, tooSoon, days: 3))).StatusCode);

        Assert.DoesNotContain(id, await SearchAsync(start, start.AddDays(2)));
        Assert.Contains(id, await SearchAsync(start, start.AddDays(3)));
        Assert.DoesNotContain(id, await SearchAsync(start, start.AddDays(11)));
    }

    // ---------------- Papers ----------------

    [Fact]
    public async Task Expired_papers_hide_the_car_and_block_bookings()
    {
        var id = await NewCarAsync(v => v.RegistrationExpires = DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        var start = DateTime.Today.AddDays(310).AddHours(8);
        Assert.DoesNotContain(id, await SearchAsync(null, null));
        var detail = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{id}");
        Assert.True(detail.GetProperty("papersExpired").GetBoolean());
        var res = await (await factory.As(Users.Customer)).PostAsJsonAsync("/api/bookings", Request(id, start));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);

        // The owner enters the renewed date: the car is back.
        await Db(async db => (await db.Vehicles.FindAsync(id))!.RegistrationExpires = DateOnly.FromDateTime(DateTime.Today.AddYears(1)));
        Assert.Contains(id, await SearchAsync(null, null));
    }

    [Fact]
    public async Task Paper_reminders_go_out_once_per_stage()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var id = await NewCarAsync(v => v.InsuranceExpires = today.AddDays(20));
        Assert.Equal(30, await RemindAndReadAsync(id, today));
        Assert.Equal(30, await RemindAndReadAsync(id, today)); // nothing new the same day
        Assert.Equal(7, await RemindAndReadAsync(id, today.AddDays(14)));
        Assert.Equal(0, await RemindAndReadAsync(id, today.AddDays(21))); // expired notice
    }

    // ---------------- Deals ----------------

    [Fact]
    public void Deals_pick_one_and_come_off_the_car_cost()
    {
        var now = new DateTime(2027, 5, 1, 8, 0, 0);
        Assert.Equal((DealKind.EarlyBird, 10), Deals.For(10, 15, now.AddDays(31), now));
        Assert.Equal((DealKind.LastMinute, 15), Deals.For(10, 15, now.AddDays(2), now));
        Assert.Equal((DealKind.None, 0), Deals.For(10, 15, now.AddDays(10), now));
        Assert.Equal((DealKind.None, 0), Deals.For(0, 0, now.AddDays(40), now));

        var plain = PricingService.Quote(2000m, null, now, now.AddDays(7));
        var deal = PricingService.Quote(2000m, null, now, now.AddDays(7), deal: DealKind.EarlyBird, dealPercent: 10);
        Assert.Equal(Math.Round((plain.VehicleCost - plain.LongRentalDiscount) * 0.10m, 2), deal.DealDiscount);
        Assert.Equal(plain.Total - deal.DealDiscount, deal.Total);
        Assert.Equal(PricingService.Payout(plain.VehicleCost - plain.LongRentalDiscount - deal.DealDiscount), deal.OwnerPayout);
    }

    [Fact]
    public async Task Early_bird_deal_shows_in_quote_search_and_booking()
    {
        var id = await NewCarAsync(v => { v.EarlyBirdPercent = 10; v.LastMinutePercent = 5; });
        var start = DateTime.Today.AddDays(320).AddHours(8);
        while (HolidayCalendar.IsPeak(DateOnly.FromDateTime(start))) start = start.AddDays(1);
        var q = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={id}&start={start:s}&end={start.AddDays(2):s}&destinationPlaceId=benguet");
        Assert.Equal("EarlyBird", q.GetProperty("dealKind").GetString());
        Assert.Equal(Math.Round(q.GetProperty("vehicleCost").GetDecimal() * 0.10m, 2), q.GetProperty("dealDiscount").GetDecimal());

        var card = (await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles?start={start:s}&end={start.AddDays(2):s}"))
            .EnumerateArray().Single(v => v.GetProperty("id").GetInt32() == id);
        Assert.Equal("EarlyBird", card.GetProperty("tripDeal").GetString());

        var b = await Ok(await (await factory.As(Users.Customer)).PostAsJsonAsync("/api/bookings", Request(id, start)));
        Assert.Equal(q.GetProperty("dealDiscount").GetDecimal(), b.GetProperty("dealDiscount").GetDecimal());
        Assert.Equal(q.GetProperty("total").GetDecimal(), b.GetProperty("totalPrice").GetDecimal());
    }

    // ---------------- Damage claims ----------------

    [Fact]
    public async Task Accepted_claim_uses_the_deposit_first_then_is_paid_online_to_the_owner()
    {
        var car = await NewCarAsync(v => v.InsuranceParticipationFee = 10_000);
        var booking = await CompletedBookingAsync(car, deposit: 3000);
        var owner = await factory.As(Users.Owner);
        var photo = await UploadAsync(owner, booking);

        // Checks: no photos, over the cap, not your booking.
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim(5000, []))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim(12_000, [photo]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.OtherOwner)).PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim(5000, [photo]))).StatusCode);

        var claim = await Ok(await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim(5000, [photo])));
        var claimId = claim.GetProperty("id").GetInt32();
        Assert.Equal("AwaitingRenter", claim.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim(100, [photo]))).StatusCode);

        // The deposit isn't released while the claim is open.
        await Db(async db => (await db.Bookings.FindAsync(booking))!.ReturnedAt = DateTime.Now.AddDays(-4));
        await Timers((db, n) => BookingTimers.ReleaseDepositsAsync(db, n, DateTime.Now));
        Assert.Equal(DepositStatus.Held, (await LoadAsync(booking)).DepositStatus);

        var renter = await factory.As(Users.Customer);
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.OtherCustomer)).PostAsync($"/api/claims/{claimId}/accept", null)).StatusCode);
        var accepted = await Ok(await renter.PostAsync($"/api/claims/{claimId}/accept", null));
        Assert.Equal("AwaitingPayment", accepted.GetProperty("status").GetString());
        Assert.Equal(3000m, accepted.GetProperty("fromDeposit").GetDecimal());
        Assert.Equal(2000m, accepted.GetProperty("toPay").GetDecimal());

        // Cash isn't allowed; online is.
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/claims/{claimId}/pay", new { method = "CashOnPickup" })).StatusCode);
        var paid = await Ok(await renter.PostAsJsonAsync($"/api/claims/{claimId}/pay", new { method = "GCash" }));
        Assert.Equal("Settled", paid.GetProperty("status").GetString());

        // The deposit is now released, keeping the claim part; the online part waits in the owner's payouts (all of it).
        await Timers((db, n) => BookingTimers.ReleaseDepositsAsync(db, n, DateTime.Now));
        var b = await LoadAsync(booking);
        Assert.Equal(DepositStatus.Refunded, b.DepositStatus);
        Assert.Equal(3000m, b.DepositDeduction);
        Assert.Equal(2000m, b.DamagePaid);
        var lines = await LedgerAsync(Users.Owner);
        Assert.Contains(lines, l => l.ClaimId == claimId && l.Amount == 2000m && l.Kind == "Damage claim");
    }

    [Fact]
    public async Task Disputed_claim_is_decided_by_an_admin()
    {
        var car = await NewCarAsync(v => v.InsuranceParticipationFee = 10_000);
        var booking = await CompletedBookingAsync(car, deposit: 0);
        var owner = await factory.As(Users.Owner);
        var claimId = (await Ok(await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim(4000, [await UploadAsync(owner, booking)]))))
            .GetProperty("id").GetInt32();

        var renter = await factory.As(Users.Customer);
        await Ok(await renter.PostAsJsonAsync($"/api/claims/{claimId}/dispute", new { note = "That scratch was already there" }));
        var admin = await factory.As(Users.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/claims/{claimId}/decide", new { approve = true, amount = 5000, note = "Too much" })).StatusCode);
        var decided = await Ok(await admin.PostAsJsonAsync($"/api/admin/claims/{claimId}/decide", new { approve = true, amount = 1500, note = "Pickup photos show a smaller scratch" }));
        Assert.Equal("AwaitingPayment", decided.GetProperty("status").GetString());
        Assert.Equal(1500m, decided.GetProperty("toPay").GetDecimal()); // no deposit on this trip
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/admin/claims/{claimId}/decide", new { approve = false, note = "Changed my mind" })).StatusCode);
    }

    [Fact]
    public async Task Unanswered_claim_goes_to_an_admin_and_late_claims_are_refused()
    {
        var car = await NewCarAsync(v => v.InsuranceParticipationFee = 10_000);
        var booking = await CompletedBookingAsync(car, deposit: 0);
        var owner = await factory.As(Users.Owner);
        var claimId = (await Ok(await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim(1000, [await UploadAsync(owner, booking)]))))
            .GetProperty("id").GetInt32();
        await Timers((db, n) => DamageClaimService.EscalateAsync(db, n, DateTime.UtcNow.AddDays(4)));
        await Db(async db => Assert.Equal(ClaimStatus.Disputed, (await db.DamageClaims.FindAsync(claimId))!.Status));

        var old = await CompletedBookingAsync(car, deposit: 0, returnedDaysAgo: 8);
        var res = await owner.PostAsJsonAsync($"/api/owner/bookings/{old}/claim", Claim(1000, [await UploadAsync(owner, old)]));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    // ---------------- Helpers ----------------

    private static object Claim(decimal amount, Guid[] photos) => new { amount, description = "Dent on the rear left door", photoIds = photos };

    private static object Listing(int minDays = 1, int? maxDays = null, int noticeHours = 0, int earlyBird = 0) => new
    {
        name = "Rules car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
        pricePerDay = 1500, plateNumber = $"RUL {Random.Shared.Next(1000, 9999)}", location = "San Jose City", isAvailable = true,
        hasInsurance = true, insuranceParticipationFee = 3000, features = Array.Empty<string>(), holidayPercent = 0, weekendPercent = 0,
        addOns = Array.Empty<object>(), instantBook = false, minDays, maxDays, noticeHours, earlyBirdPercent = earlyBird,
    };

    private static object Request(int car, DateTime start, int days = 2) => new
    {
        vehicleId = car, withDriver = false, start, end = start.AddDays(days),
        acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
        pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
    };

    private static async Task<JsonElement> Ok(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<List<int>> SearchAsync(DateTime? start, DateTime? end)
    {
        var url = start is { } s && end is { } e ? $"/api/vehicles?start={s:s}&end={e:s}" : "/api/vehicles";
        return [.. (await factory.Anonymous().GetFromJsonAsync<JsonElement>(url)).EnumerateArray().Select(v => v.GetProperty("id").GetInt32())];
    }

    private async Task Db(Func<AppDbContext, Task> work)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await work(db);
        await db.SaveChangesAsync();
    }

    private async Task Timers(Func<AppDbContext, INotifier, Task<int>> job)
    {
        using var scope = factory.Services.CreateScope();
        await job(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<INotifier>());
    }

    private async Task<Booking> LoadAsync(int id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Bookings.AsNoTracking().FirstAsync(b => b.Id == id);
    }

    private async Task<List<PayoutLine>> LedgerAsync(string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await PayoutLedger.UnpaidAsync(db, (await db.Users.FirstAsync(u => u.Email == email)).Id);
    }

    private async Task<int?> RemindAndReadAsync(int carId, DateOnly today)
    {
        int? stage = null;
        await Timers((db, n) => BookingTimers.RemindPapersAsync(db, n, today));
        await Db(async db => stage = (await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == carId)).InsuranceReminder);
        return stage;
    }

    /// <summary>A copy of the demo Vios owned by the demo owner, changed by <paramref name="change"/>.</summary>
    private async Task<int> NewCarAsync(Action<Vehicle> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var car = await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == 1);
        car.Id = 0;
        car.PlateNumber = $"RUL {Random.Shared.Next(1000, 9999)}";
        car.OwnerId = (await db.Users.FirstAsync(u => u.Email == Users.Owner)).Id;
        change(car);
        db.Vehicles.Add(car);
        await db.SaveChangesAsync();
        return car.Id;
    }

    /// <summary>A finished, paid trip by the demo customer, returned <paramref name="returnedDaysAgo"/> days ago.</summary>
    private async Task<int> CompletedBookingAsync(int vehicleId, decimal deposit, int returnedDaysAgo = 1)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.FirstAsync(u => u.Email == Users.Customer);
        var end = DateTime.Now.AddDays(-returnedDaysAgo);
        var q = PricingService.Quote(1800m, null, end.AddDays(-2), end);
        var booking = new Booking
        {
            CustomerId = user.Id, VehicleId = vehicleId, PickupLocation = "San Jose City", Destination = "San Jose City",
            StartDate = end.AddDays(-2), EndDate = end, ReturnedAt = end, VehicleCost = q.VehicleCost, TotalPrice = q.Total,
            OwnerPayout = q.OwnerPayout, PlatformFee = q.PlatformFee, Status = BookingStatus.Completed,
            PaymentMethod = PaymentMethod.GCash, IsPaid = true, CreatedAt = DateTime.UtcNow.AddDays(-10),
            SecurityDeposit = deposit, DepositStatus = deposit > 0 ? DepositStatus.Held : DepositStatus.None,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking.Id;
    }

    private static async Task<Guid> UploadAsync(HttpClient owner, int bookingId)
    {
        var res = await owner.PostAsync("/api/files", TestImages.Form(TestImages.Png, bookingId: bookingId));
        return (await Ok(res)).GetProperty("id").GetGuid();
    }
}
