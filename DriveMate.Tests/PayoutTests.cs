using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DriveMate.Tests;

/// <summary>
/// Payouts: DriveMate keeps its 15% and sends owners and drivers the rest after the trip.
/// Admins see who is owed and record each transfer; a booking is never paid out twice.
/// </summary>
public class PayoutTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    /// <summary>A finished (or owner-cancelled) booking on Maria's Vios, straight into the database.</summary>
    private async Task<int> AddBooking(BookingStatus status, PaymentMethod method, decimal ownerPayout, decimal deduction = 0m, decimal penalty = 0m)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bea = await db.Users.SingleAsync(u => u.Email == Users.OtherCustomer);
        var start = DateTime.Today.AddDays(-60 - await db.Bookings.CountAsync());
        var booking = new Booking
        {
            CustomerId = bea.Id, VehicleId = 1, Status = status, StartDate = start, EndDate = start.AddDays(1),
            PickupLocation = "San Jose City", Destination = "Baguio",
            VehicleCost = 4000, TotalPrice = 4000, OwnerPayout = ownerPayout, PlatformFee = 600,
            DepositDeduction = deduction, OwnerPenalty = penalty, PaymentMethod = method, IsPaid = true,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking.Id;
    }

    private static JsonElement Payee(JsonElement list, string name, string role) =>
        list.GetProperty("payees").EnumerateArray()
            .Single(p => p.GetProperty("name").GetString()!.Contains(name) && p.GetProperty("role").GetString() == role);

    private static bool HasPayee(JsonElement list, string name) =>
        list.GetProperty("payees").EnumerateArray().Any(p => p.GetProperty("name").GetString()!.Contains(name));

    [Fact]
    public async Task Admin_pays_an_owner_what_is_owed_and_those_trips_are_not_owed_again()
    {
        var trip = await AddBooking(BookingStatus.Completed, PaymentMethod.GCash, 3400, deduction: 200);
        var cash = await AddBooking(BookingStatus.Completed, PaymentMethod.CashOnPickup, 3400);
        var penalty = await AddBooking(BookingStatus.Cancelled, PaymentMethod.Maya, 0, penalty: 600);

        var admin = await factory.As(Users.Admin);
        var maria = Payee(await admin.GetFromJsonAsync<JsonElement>("/api/admin/payouts"), "Jazer", "Owner");
        var lines = maria.GetProperty("lines").EnumerateArray().ToList();
        var ids = lines.Select(l => l.GetProperty("bookingId").GetInt32()).ToList();

        Assert.Contains(trip, ids);
        Assert.DoesNotContain(cash, ids); // she already got the cash from the customer
        Assert.Equal(3600m, lines.Single(l => l.GetProperty("bookingId").GetInt32() == trip).GetProperty("amount").GetDecimal()); // share + kept deposit
        Assert.Equal(-600m, lines.Single(l => l.GetProperty("bookingId").GetInt32() == penalty).GetProperty("amount").GetDecimal());
        var owed = maria.GetProperty("owed").GetDecimal();
        Assert.Equal(lines.Sum(l => l.GetProperty("amount").GetDecimal()), owed);

        var userId = maria.GetProperty("userId").GetString();
        // The amount on screen is out of date: refused, so the admin doesn't send the wrong amount.
        var stale = await admin.PostAsJsonAsync("/api/admin/payouts", new { userId, amount = owed + 100, method = "GCash" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var paid = await admin.PostAsJsonAsync("/api/admin/payouts", new { userId, amount = owed, method = "GCash", reference = "GC-12345" });
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);

        // Nothing is owed to Maria any more, and paying again is refused.
        var after = await admin.GetFromJsonAsync<JsonElement>("/api/admin/payouts");
        Assert.False(HasPayee(after, "Jazer"));
        Assert.Equal("Owner", after.GetProperty("history")[0].GetProperty("role").GetString()); // shown under Car owners
        Assert.True(after.GetProperty("paidThisMonth").GetDecimal() >= owed);
        var again = await admin.PostAsJsonAsync("/api/admin/payouts", new { userId, amount = owed, method = "GCash" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);

        // Maria sees it on her Earnings tab and gets a notification with the reference.
        var owner = await factory.As(Users.Owner);
        var mine = await owner.GetFromJsonAsync<JsonElement>("/api/payouts/mine");
        Assert.Equal(0m, mine.GetProperty("waiting").GetDecimal());
        Assert.True(mine.GetProperty("paidOut").GetDecimal() >= owed); // other tests in this class may have paid her too
        Assert.Equal("GC-12345", mine.GetProperty("payouts")[0].GetProperty("reference").GetString());
        var notes = await owner.GetStringAsync("/api/notifications");
        Assert.Contains("Payout sent", notes);
        Assert.Contains("GC-12345", notes);

        // Each booking points at the payout, so it can't be paid twice.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.NotNull((await db.Bookings.SingleAsync(b => b.Id == trip)).OwnerPayoutRecordId);
        Assert.Null((await db.Bookings.SingleAsync(b => b.Id == cash)).OwnerPayoutRecordId);
        Assert.Contains(await db.AuditLogs.Select(a => a.Action).ToListAsync(), a => a == "PayoutSent");
    }

    [Fact]
    public async Task A_payout_receipt_breaks_down_every_booking_and_only_the_payee_and_admins_see_it()
    {
        var trip = await AddBooking(BookingStatus.Completed, PaymentMethod.GCash, 3400, deduction: 200);
        var penalty = await AddBooking(BookingStatus.Cancelled, PaymentMethod.Maya, 0, penalty: 600);
        var admin = await factory.As(Users.Admin);
        var maria = Payee(await admin.GetFromJsonAsync<JsonElement>("/api/admin/payouts"), "Jazer", "Owner");
        var owed = maria.GetProperty("owed").GetDecimal();
        var paid = await admin.PostAsJsonAsync("/api/admin/payouts",
            new { userId = maria.GetProperty("userId").GetString(), amount = owed, method = "GCash", reference = "GC-777" });
        var payoutId = (await paid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        // Maria opens her own receipt: the bookings add up to what was sent, and each booking's lines add up to its subtotal.
        var owner = await factory.As(Users.Owner);
        var receipt = await owner.GetFromJsonAsync<JsonElement>($"/api/payouts/{payoutId}/receipt");
        Assert.Equal("GC-777", receipt.GetProperty("reference").GetString());
        Assert.Equal("Owner", receipt.GetProperty("role").GetString());
        var bookings = receipt.GetProperty("bookings").EnumerateArray().ToList();
        Assert.Equal(owed, bookings.Sum(b => b.GetProperty("subtotal").GetDecimal()));
        Assert.Equal(owed, receipt.GetProperty("amount").GetDecimal());
        foreach (var b in bookings)
            Assert.Equal(b.GetProperty("subtotal").GetDecimal(), b.GetProperty("items").EnumerateArray().Sum(i => i.GetProperty("amount").GetDecimal()));

        var tripLines = bookings.Single(b => b.GetProperty("bookingId").GetInt32() == trip).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("label").GetString()!).ToList();
        Assert.Contains("Car rental", tripLines);
        Assert.Contains(tripLines, l => l.StartsWith("DriveMate fee (15%)"));
        Assert.Contains(tripLines, l => l.StartsWith("Kept from deposit"));
        var penaltyLines = bookings.Single(b => b.GetProperty("bookingId").GetInt32() == penalty).GetProperty("items");
        Assert.Equal(-600m, penaltyLines.EnumerateArray().Single().GetProperty("amount").GetDecimal());

        // The admin can open it too; another owner or a driver can't (they get "not found"), customers are refused.
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/payouts/{payoutId}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.OtherOwner)).GetAsync($"/api/payouts/{payoutId}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await factory.As(Users.Driver)).GetAsync($"/api/payouts/{payoutId}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As(Users.Customer)).GetAsync($"/api/payouts/{payoutId}/receipt")).StatusCode);
    }

    [Fact]
    public async Task Drivers_are_owed_their_share_of_finished_trips()
    {
        var admin = await factory.As(Users.Admin);
        var paolo = Payee(await admin.GetFromJsonAsync<JsonElement>("/api/admin/payouts"), "Cloude", "Driver");
        Assert.True(paolo.GetProperty("owed").GetDecimal() > 0); // the seeded Fortuner trip with Paolo driving

        var driver = await factory.As(Users.Driver);
        var mine = await driver.GetFromJsonAsync<JsonElement>("/api/payouts/mine");
        Assert.Equal(paolo.GetProperty("owed").GetDecimal(), mine.GetProperty("waiting").GetDecimal());
    }

    [Fact]
    public async Task Only_admins_record_payouts_and_customers_have_none()
    {
        var owner = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/admin/payouts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await owner.PostAsJsonAsync("/api/admin/payouts", new { userId = "x", amount = 1, method = "GCash" })).StatusCode);
        var customer = await factory.As(Users.Customer);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/payouts/mine")).StatusCode);
    }
}
