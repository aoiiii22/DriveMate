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
/// Three growth features:
/// - Extras (add-ons): DriveMate's fixed list, the owner's price, per day or per trip; the owner gets 85%.
/// - Instant book: on a car that allows it, a customer who passes every check skips the owner's approval.
/// - Invite friends: ₱200 off the friend's first trip, then ₱200 for the inviter once that trip is completed.
/// </summary>
public class AddOnsInstantBookReferralTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public void Extras_cost_per_day_or_per_trip_and_the_owner_gets_85_percent()
    {
        Assert.Equal(300m, AddOnCatalog.Cost(AddOnKind.ChildSeat, 150m, 2));   // per day
        Assert.Equal(2500m, AddOnCatalog.Cost(AddOnKind.FullTank, 2500m, 2));  // per trip

        var start = new DateTime(2027, 3, 1, 8, 0, 0);
        var q = PricingService.Quote(2000m, null, start, start.AddDays(2)) with { AddOnsCost = 1000m };
        Assert.Equal(5000m, q.Total);
        Assert.Equal(PricingService.Payout(5000m), q.OwnerPayout);
    }

    [Fact]
    public async Task Owner_lists_extras_and_instant_book_and_each_extra_only_once()
    {
        var owner = await factory.As(Users.Owner);
        var res = await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(new { kind = "ChildSeat", price = 150 }, new { kind = "FullTank", price = 2500 }));
        var car = await Ok(res);
        Assert.True(car.GetProperty("instantBook").GetBoolean());
        Assert.Equal(2, car.GetProperty("addOns").GetArrayLength());

        var detail = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{car.GetProperty("id").GetInt32()}");
        Assert.True(detail.GetProperty("instantBook").GetBoolean());
        var seat = detail.GetProperty("addOns").EnumerateArray().Single(a => a.GetProperty("kind").GetString() == "ChildSeat");
        Assert.True(seat.GetProperty("perDay").GetBoolean());
        Assert.Equal(150m, seat.GetProperty("price").GetDecimal());

        var twice = await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(new { kind = "ChildSeat", price = 150 }, new { kind = "ChildSeat", price = 200 }));
        Assert.Equal(HttpStatusCode.BadRequest, twice.StatusCode);
        Assert.Equal(5, (await factory.Anonymous().GetFromJsonAsync<JsonElement>("/api/vehicles/add-ons")).GetArrayLength());
    }

    [Fact]
    public async Task Chosen_extras_are_priced_in_the_quote_and_saved_on_the_booking()
    {
        var car = await NewCarAsync(instantBook: false);
        var start = DateTime.Today.AddDays(400).AddHours(8);
        var q = await factory.Anonymous().GetFromJsonAsync<JsonElement>(
            $"/api/bookings/quote?vehicleId={car}&start={start:s}&end={start.AddDays(2):s}&destinationPlaceId=benguet&addOns=ChildSeat&addOns=FullTank");
        Assert.Equal(150m * 2 + 2500m, q.GetProperty("addOnsCost").GetDecimal());
        Assert.Equal(2, q.GetProperty("addOns").GetArrayLength());

        // An extra this car doesn't offer is refused.
        var bad = await factory.Anonymous().GetAsync($"/api/bookings/quote?vehicleId={car}&start={start:s}&end={start.AddDays(2):s}&addOns=CampingGear");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var mark = await factory.As(Users.Customer);
        var b = await Ok(await mark.PostAsJsonAsync("/api/bookings", Request(car, start, "ChildSeat", "FullTank")));
        Assert.Equal(2800m, b.GetProperty("addOnsCost").GetDecimal());
        // Same as the visitor quote, less any invite reward this customer has (another test may have earned one).
        Assert.Equal(q.GetProperty("total").GetDecimal() - b.GetProperty("promoDiscount").GetDecimal(), b.GetProperty("totalPrice").GetDecimal());
        Assert.Equal("AwaitingApproval", b.GetProperty("status").GetString()); // this car has no Instant book

        // The owner sees what to prepare.
        var owner = await factory.As(Users.Owner);
        var mine = (await owner.GetFromJsonAsync<JsonElement>("/api/owner/bookings")).EnumerateArray()
            .Single(x => x.GetProperty("id").GetInt32() == b.GetProperty("id").GetInt32());
        Assert.Contains("Child car seat", mine.GetProperty("addOns").EnumerateArray().Select(a => a.GetString()));
    }

    [Fact]
    public async Task Instant_book_skips_the_owner_only_when_every_check_passes()
    {
        var car = await NewCarAsync(instantBook: true);
        var mark = await factory.As(Users.Customer);

        // A brand-new account gets a "New account" warning, so the owner still decides.
        await SetJoinedAsync(Users.Customer, DateTime.UtcNow);
        var start = DateTime.Today.AddDays(420).AddHours(8);
        var q = await mark.GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={car}&start={start:s}&end={start.AddDays(2):s}");
        Assert.False(q.GetProperty("instantBook").GetBoolean());
        var waiting = await Ok(await mark.PostAsJsonAsync("/api/bookings", Request(car, start)));
        Assert.Equal("AwaitingApproval", waiting.GetProperty("status").GetString());
        Assert.False(waiting.GetProperty("instantBooked").GetBoolean());

        // Joined a while ago, ID approved, details complete, clean history: straight to payment.
        await SetJoinedAsync(Users.Customer, DateTime.UtcNow.AddMonths(-3));
        var later = start.AddDays(10);
        q = await mark.GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={car}&start={later:s}&end={later.AddDays(2):s}");
        Assert.True(q.GetProperty("instantBook").GetBoolean());
        var instant = await Ok(await mark.PostAsJsonAsync("/api/bookings", Request(car, later)));
        Assert.Equal("Pending", instant.GetProperty("status").GetString());
        Assert.True(instant.GetProperty("instantBooked").GetBoolean());
        Assert.True(instant.GetProperty("canPay").GetBoolean());
    }

    [Fact]
    public async Task Invite_code_gives_the_friend_200_off_then_the_inviter_200_after_their_trip()
    {
        var mark = await factory.As(Users.Customer);
        var code = (await mark.GetFromJsonAsync<JsonElement>("/api/referrals/mine")).GetProperty("code").GetString()!;

        var wrong = await factory.Anonymous().PostAsJsonAsync("/api/auth/register", Register("nope", "NOPE0000"));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var email = $"friend{Random.Shared.Next(100000, 999999)}@example.com";
        await Ok(await factory.Anonymous().PostAsJsonAsync("/api/auth/register", Register(email, code.ToLowerInvariant())));
        var friend = await factory.As(email);
        var mine = await friend.GetFromJsonAsync<JsonElement>("/api/referrals/mine");
        Assert.Equal(200m, mine.GetProperty("available").GetDecimal());
        Assert.Equal("Welcome", mine.GetProperty("rewards")[0].GetProperty("kind").GetString());

        // The friend's quote is ₱200 lower than the same trip for a visitor (it comes off DriveMate's fee).
        var start = DateTime.Today.AddDays(440).AddHours(8);
        var url = $"/api/bookings/quote?vehicleId=1&start={start:s}&end={start.AddDays(3):s}";
        var plain = await factory.Anonymous().GetFromJsonAsync<JsonElement>(url);
        var withReward = await friend.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(200m, withReward.GetProperty("referralDiscount").GetDecimal());
        Assert.Equal(plain.GetProperty("total").GetDecimal() - 200m, withReward.GetProperty("total").GetDecimal());
        Assert.Equal(plain.GetProperty("vehicleCost").GetDecimal(), withReward.GetProperty("vehicleCost").GetDecimal());

        // Once the friend completes a trip, the inviter gets a reward, only once.
        var before = (await mark.GetFromJsonAsync<JsonElement>("/api/referrals/mine")).GetProperty("rewarded").GetInt32();
        await AddCompletedTripAsync(email);
        await RewardInvitersAsync();
        await RewardInvitersAsync();
        var after = await mark.GetFromJsonAsync<JsonElement>("/api/referrals/mine");
        Assert.Equal(before + 1, after.GetProperty("rewarded").GetInt32());
        Assert.Equal(1, after.GetProperty("invited").GetInt32() - (await InvitedBeforeAsync(email)));
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static object Listing(params object[] addOns) => new
    {
        name = "Extras car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
        pricePerDay = 1500, plateNumber = $"ADD {Random.Shared.Next(1000, 9999)}", location = "San Jose City", isAvailable = true,
        hasInsurance = true, insuranceParticipationFee = 3000, features = Array.Empty<string>(), holidayPercent = 0,
        addOns, instantBook = true,
    };

    private static object Request(int car, DateTime start, params string[] addOns) => new
    {
        vehicleId = car, withDriver = false, start, end = start.AddDays(2),
        acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
        pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet", addOns,
    };

    private static object Register(string email, string code) => new
    {
        fullName = "Invited Friend", email, password = DriveMateFactory.DemoPassword, referralCode = code,
    };

    /// <summary>A copy of the demo owner's Vios with a child seat (₱150/day) and a full tank (₱2,500/trip).</summary>
    private async Task<int> NewCarAsync(bool instantBook)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var car = await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == 1);
        car.Id = 0;
        car.PlateNumber = $"ADD {Random.Shared.Next(1000, 9999)}";
        car.InstantBook = instantBook;
        car.AddOns = [new VehicleAddOn { Kind = AddOnKind.ChildSeat, Price = 150 }, new VehicleAddOn { Kind = AddOnKind.FullTank, Price = 2500 }];
        db.Vehicles.Add(car);
        await db.SaveChangesAsync();
        return car.Id;
    }

    private async Task SetJoinedAsync(string email, DateTime utc)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Where(u => u.Email == email)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedAt, utc));
    }

    private async Task AddCompletedTripAsync(string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.FirstAsync(u => u.Email == email);
        var from = DateTime.Now.AddDays(-5);
        var q = PricingService.Quote(1800m, null, from, from.AddDays(2));
        db.Bookings.Add(new Booking
        {
            CustomerId = user.Id, VehicleId = 1, PickupLocation = "San Jose City", Destination = "San Jose City",
            StartDate = from, EndDate = from.AddDays(2), VehicleCost = q.VehicleCost, TotalPrice = q.Total,
            OwnerPayout = q.OwnerPayout, PlatformFee = q.PlatformFee, Status = BookingStatus.Completed,
            PaymentMethod = PaymentMethod.GCash, IsPaid = true, ApprovedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    private async Task RewardInvitersAsync()
    {
        using var scope = factory.Services.CreateScope();
        await Referrals.RewardInvitersAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            scope.ServiceProvider.GetRequiredService<INotifier>(), DateTime.UtcNow);
    }

    /// <summary>How many other people the inviter had brought in before this friend (other tests may add some).</summary>
    private async Task<int> InvitedBeforeAsync(string friendEmail)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var friend = await db.Users.FirstAsync(u => u.Email == friendEmail);
        return await db.Users.CountAsync(u => u.ReferredById == friend.ReferredById && u.Id != friend.Id);
    }
}
