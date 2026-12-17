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
/// Moving a trip to new dates, Metro Manila number coding, traffic fines and toll bills after a trip,
/// and alerts for renters who saved a car. Each test uses its own new car, so other tests' bookings don't get in the way.
/// </summary>
public class TripChangesFinesCodingTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    // ---------------- Number coding ----------------

    [Theory]
    [InlineData("ABC 1231", DayOfWeek.Monday)]
    [InlineData("NBC 1234", DayOfWeek.Tuesday)]
    [InlineData("XYZ 905", DayOfWeek.Wednesday)]
    [InlineData("AAA 7", DayOfWeek.Thursday)]
    [InlineData("ZZZ 1230", DayOfWeek.Friday)]
    [InlineData("Z 9", DayOfWeek.Friday)]
    public void Coding_day_comes_from_the_plates_last_digit(string plate, DayOfWeek day) =>
        Assert.Equal(day, NumberCoding.DayFor(plate));

    [Fact]
    public void Plates_without_a_digit_have_no_coding_day_and_trips_list_their_coded_dates()
    {
        Assert.Null(NumberCoding.DayFor("NO PLATE"));
        Assert.Null(NumberCoding.DayFor(null));
        Assert.Empty(NumberCoding.CodedDates("NO PLATE", new DateTime(2027, 3, 1, 8, 0, 0), new DateTime(2027, 3, 8, 8, 0, 0)));

        // Mon Mar 1 to Mon Mar 8, 2027: a plate ending in 1 is coded on both Mondays.
        var dates = NumberCoding.CodedDates("ABC 1231", new DateTime(2027, 3, 1, 8, 0, 0), new DateTime(2027, 3, 8, 8, 0, 0));
        Assert.Equal([new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 8)], dates);
    }

    [Fact]
    public async Task Car_page_shows_the_coding_day()
    {
        var car = await NewCarAsync(v => v.PlateNumber = "COD 1234");
        var detail = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{car}");
        Assert.Equal("Tuesday", detail.GetProperty("codingDay").GetString());
    }

    // ---------------- Date changes ----------------

    [Fact]
    public async Task Longer_new_dates_need_the_owner_then_the_difference_paid_online()
    {
        var car = await NewCarAsync();
        var start = DateTime.Today.AddDays(40).AddHours(8);
        var id = await AddTripAsync(car, start, days: 2);
        var renter = await factory.As(Users.Customer);
        var before = await BookingAsync(renter, id);
        Assert.True(before.GetProperty("canChangeDates").GetBoolean());

        var newStart = start.AddDays(10);
        var preview = await Ok(await renter.GetAsync($"/api/bookings/{id}/date-change/quote?start={newStart:s}&end={newStart.AddDays(3):s}"));
        Assert.True(preview.GetProperty("difference").GetDecimal() > 0); // 3 days instead of 2
        Assert.Equal(before.GetProperty("totalPrice").GetDecimal(), preview.GetProperty("oldTotal").GetDecimal());

        var asked = await Ok(await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change", new { start = newStart, end = newStart.AddDays(3) }));
        var change = asked.GetProperty("dateChange");
        Assert.Equal("AwaitingOwner", change.GetProperty("status").GetString());
        Assert.False(asked.GetProperty("canChangeDates").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict,
            (await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change", new { start = newStart, end = newStart.AddDays(2) })).StatusCode);
        var changeId = change.GetProperty("id").GetInt32();

        // Nothing to pay before the owner agrees; the trip keeps its dates until paid.
        Assert.Equal(HttpStatusCode.BadRequest, (await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change/{changeId}/pay", new { method = "GCash" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.OtherOwner)).PostAsync($"/api/owner/date-changes/{changeId}/accept", null)).StatusCode);
        var owner = await factory.As(Users.Owner);
        var accepted = await Ok(await owner.PostAsync($"/api/owner/date-changes/{changeId}/accept", null));
        Assert.Equal("AwaitingPayment", accepted.GetProperty("status").GetString());
        Assert.Equal(start, (await BookingAsync(renter, id)).GetProperty("startDate").GetDateTime());

        Assert.Equal(HttpStatusCode.BadRequest,
            (await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change/{changeId}/pay", new { method = "CashOnPickup" })).StatusCode);
        var paid = await Ok(await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change/{changeId}/pay", new { method = "GCash" }));
        Assert.Equal("Done", paid.GetProperty("dateChange").GetProperty("status").GetString());
        Assert.Equal(newStart, paid.GetProperty("startDate").GetDateTime());
        Assert.Equal(newStart.AddDays(3), paid.GetProperty("endDate").GetDateTime());
        Assert.Equal(preview.GetProperty("totalPrice").GetDecimal(), paid.GetProperty("totalPrice").GetDecimal());
        Assert.True(paid.GetProperty("canChangeDates").GetBoolean()); // can move it again later
    }

    [Fact]
    public async Task Cheaper_new_dates_apply_when_the_owner_accepts_and_a_decline_keeps_the_trip()
    {
        var car = await NewCarAsync();
        var start = DateTime.Today.AddDays(50).AddHours(8);
        var id = await AddTripAsync(car, start, days: 3);
        var renter = await factory.As(Users.Customer);
        var owner = await factory.As(Users.Owner);

        // First a decline: the reason reaches the renter, and they can ask again.
        var first = (await Ok(await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change", new { start = start.AddDays(1), end = start.AddDays(3) })))
            .GetProperty("dateChange").GetProperty("id").GetInt32();
        await Ok(await owner.PostAsJsonAsync($"/api/owner/date-changes/{first}/decline", new { reason = "Car is in the shop" }));
        var declined = await BookingAsync(renter, id);
        Assert.Equal("Car is in the shop", declined.GetProperty("dateChange").GetProperty("declineReason").GetString());
        Assert.Equal(start, declined.GetProperty("startDate").GetDateTime());

        var oldTotal = declined.GetProperty("totalPrice").GetDecimal();
        var second = (await Ok(await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change", new { start = start.AddDays(7), end = start.AddDays(9) })))
            .GetProperty("dateChange");
        Assert.True(second.GetProperty("difference").GetDecimal() < 0); // 2 days instead of 3: refunded
        var done = await Ok(await owner.PostAsync($"/api/owner/date-changes/{second.GetProperty("id").GetInt32()}/accept", null));
        Assert.Equal("Done", done.GetProperty("status").GetString());

        var moved = await LoadAsync(id);
        Assert.Equal(start.AddDays(7), moved.StartDate);
        Assert.Equal(oldTotal + second.GetProperty("difference").GetDecimal(), moved.TotalPrice);
        Assert.Equal(moved.TotalPrice, second.GetProperty("totalPrice").GetDecimal());
    }

    [Fact]
    public async Task Only_upcoming_online_paid_trips_with_free_dates_can_move()
    {
        var car = await NewCarAsync();
        var start = DateTime.Today.AddDays(60).AddHours(8);
        var renter = await factory.As(Users.Customer);

        var cash = await AddTripAsync(car, start, days: 2, method: PaymentMethod.CashOnPickup);
        Assert.False((await BookingAsync(renter, cash)).GetProperty("canChangeDates").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest,
            (await renter.PostAsJsonAsync($"/api/bookings/{cash}/date-change", new { start = start.AddDays(20), end = start.AddDays(22) })).StatusCode);

        // Less than 24 hours before pick-up.
        var soon = await AddTripAsync(await NewCarAsync(), DateTime.Now.AddHours(20), days: 2);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await renter.PostAsJsonAsync($"/api/bookings/{soon}/date-change", new { start = start, end = start.AddDays(2) })).StatusCode);

        // The new dates overlap another trip on the same car; moving within its own dates is fine.
        var mine = await AddTripAsync(car, start.AddDays(10), days: 2);
        Assert.Equal(HttpStatusCode.Conflict,
            (await renter.PostAsJsonAsync($"/api/bookings/{mine}/date-change", new { start = start.AddDays(1), end = start.AddDays(3) })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await renter.PostAsJsonAsync($"/api/bookings/{mine}/date-change", new { start = start.AddDays(11), end = start.AddDays(13) })).StatusCode);
    }

    [Fact]
    public async Task Unanswered_date_changes_expire()
    {
        var start = DateTime.Today.AddDays(70).AddHours(8);
        var id = await AddTripAsync(await NewCarAsync(), start, days: 2);
        var renter = await factory.As(Users.Customer);
        var changeId = (await Ok(await renter.PostAsJsonAsync($"/api/bookings/{id}/date-change", new { start = start.AddDays(2), end = start.AddDays(4) })))
            .GetProperty("dateChange").GetProperty("id").GetInt32();

        await Timers((db, n) => TripChangeService.ExpireAsync(db, n, DateTime.UtcNow.AddHours(13)));
        var owner = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/owner/date-changes/{changeId}/accept", null)).StatusCode);
        var b = await BookingAsync(renter, id);
        Assert.Equal("Expired", b.GetProperty("dateChange").GetProperty("status").GetString());
        Assert.True(b.GetProperty("canChangeDates").GetBoolean());
    }

    // ---------------- Fines and tolls ----------------

    [Fact]
    public async Task Fines_and_tolls_can_be_billed_for_30_days_with_no_insurance_cap()
    {
        var car = await NewCarAsync(v => v.InsuranceParticipationFee = 1000);
        var booking = await CompletedBookingAsync(car, returnedDaysAgo: 20);
        var owner = await factory.As(Users.Owner);
        var photo = await UploadAsync(owner, booking);

        // Damage is too late after 7 days; a fine isn't, and isn't capped by the participation fee.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim("Damage", 500, photo))).StatusCode);
        var fine = await Ok(await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim("TrafficFine", 2000, photo)));
        Assert.Equal("TrafficFine", fine.GetProperty("kind").GetString());
        var toll = await Ok(await owner.PostAsJsonAsync($"/api/owner/bookings/{booking}/claim", Claim("Toll", 350, photo)));

        var renter = await factory.As(Users.Customer);
        foreach (var c in new[] { fine, toll })
        {
            var id = c.GetProperty("id").GetInt32();
            await Ok(await renter.PostAsync($"/api/claims/{id}/accept", null));
            await Ok(await renter.PostAsJsonAsync($"/api/claims/{id}/pay", new { method = "Maya" }));
        }
        Assert.Equal(2350m, (await LoadAsync(booking)).DamagePaid); // both payments count

        var lines = await LedgerAsync(Users.Owner);
        Assert.Contains(lines, l => l.ClaimId == fine.GetProperty("id").GetInt32() && l.Kind == "Traffic fine" && l.Amount == 2000m);
        Assert.Contains(lines, l => l.ClaimId == toll.GetProperty("id").GetInt32() && l.Kind == "Toll bill" && l.Amount == 350m);

        var old = await CompletedBookingAsync(car, returnedDaysAgo: 31);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await owner.PostAsJsonAsync($"/api/owner/bookings/{old}/claim", Claim("Toll", 350, await UploadAsync(owner, old)))).StatusCode);
    }

    // ---------------- Favorite car alerts ----------------

    [Fact]
    public void Alerts_only_for_changes_that_help_renters()
    {
        var before = new FavoriteAlerts.Snapshot(2000, 0, Bookable: true);
        Assert.Contains("dropped", FavoriteAlerts.WhatChanged(before, before with { PricePerDay = 1800 }, "Vios"));
        Assert.Contains("10%", FavoriteAlerts.WhatChanged(before, before with { BestDeal = 10 }, "Vios"));
        Assert.Contains("booked again", FavoriteAlerts.WhatChanged(before with { Bookable = false }, before, "Vios"));
        Assert.Null(FavoriteAlerts.WhatChanged(before, before with { PricePerDay = 2500 }, "Vios"));
        Assert.Null(FavoriteAlerts.WhatChanged(before, before with { PricePerDay = 1500, Bookable = false }, "Vios")); // hidden: no alert
    }

    [Fact]
    public async Task Renters_who_saved_the_car_hear_once_a_day()
    {
        var car = await NewCarAsync();
        string customerId = "";
        await Db(async db =>
        {
            customerId = (await db.Users.FirstAsync(u => u.Email == Users.Customer)).Id;
            db.Favorites.Add(new Favorite { UserId = customerId, VehicleId = car });
        });

        var before = new FavoriteAlerts.Snapshot(5000, 0, true);
        Assert.Equal(1, await AlertAsync(car, before));
        Assert.Equal(0, await AlertAsync(car, before)); // already told today

        int count = 0;
        await Db(async db => count = await db.Notifications.CountAsync(n => n.UserId == customerId && n.Page == FavoriteAlerts.Page && n.BookingId == car));
        Assert.Equal(1, count);
    }

    // ---------------- Helpers ----------------

    private async Task<int> AlertAsync(int car, FavoriteAlerts.Snapshot before)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var v = await db.Vehicles.FirstAsync(x => x.Id == car);
        var sent = await FavoriteAlerts.SendAsync(db, scope.ServiceProvider.GetRequiredService<INotifier>(), v, before,
            FavoriteAlerts.Take(v, DateOnly.FromDateTime(DateTime.Today)), DateTime.UtcNow);
        await db.SaveChangesAsync();
        return sent;
    }

    private static object Claim(string kind, decimal amount, Guid photo) =>
        new { kind, amount, description = "NCAP notice for this trip's dates", photoIds = new[] { photo } };

    private static async Task<JsonElement> Ok(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> BookingAsync(HttpClient customer, int id) =>
        await customer.GetFromJsonAsync<JsonElement>($"/api/bookings/{id}");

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

    /// <summary>A copy of the demo Vios owned by the demo owner, with no trip rules or deals, changed by <paramref name="change"/>.</summary>
    private async Task<int> NewCarAsync(Action<Vehicle>? change = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var car = await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == 1);
        car.Id = 0;
        car.PlateNumber = $"CHG {Random.Shared.Next(1000, 9999)}";
        car.OwnerId = (await db.Users.FirstAsync(u => u.Email == Users.Owner)).Id;
        car.IsAvailable = true;
        car.MinDays = 1;
        car.MaxDays = null;
        car.NoticeHours = 0;
        car.EarlyBirdPercent = 0;
        car.LastMinutePercent = 0;
        car.RegistrationExpires = null;
        car.InsuranceExpires = null;
        change?.Invoke(car);
        db.Vehicles.Add(car);
        await db.SaveChangesAsync();
        return car.Id;
    }

    /// <summary>The demo customer's confirmed, paid trip on this car.</summary>
    private async Task<int> AddTripAsync(int carId, DateTime start, int days, PaymentMethod method = PaymentMethod.GCash)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var customer = await db.Users.FirstAsync(u => u.Email == Users.Customer);
        var q = PricingService.Quote(1800m, null, start, start.AddDays(days));
        var b = new Booking
        {
            CustomerId = customer.Id, VehicleId = carId, PickupLocation = "San Jose City", Destination = "San Jose City",
            StartDate = start, EndDate = start.AddDays(days), VehicleCost = q.VehicleCost, TotalPrice = q.Total,
            OwnerPayout = q.OwnerPayout, PlatformFee = q.PlatformFee, Status = BookingStatus.Confirmed,
            PaymentMethod = method, IsPaid = method != PaymentMethod.CashOnPickup, ApprovedAt = DateTime.UtcNow,
        };
        db.Bookings.Add(b);
        await db.SaveChangesAsync();
        return b.Id;
    }

    /// <summary>A finished, paid trip by the demo customer, returned <paramref name="returnedDaysAgo"/> days ago, no deposit.</summary>
    private async Task<int> CompletedBookingAsync(int vehicleId, int returnedDaysAgo)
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
            PaymentMethod = PaymentMethod.GCash, IsPaid = true, CreatedAt = DateTime.UtcNow.AddDays(-40),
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
