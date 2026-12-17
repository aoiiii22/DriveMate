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

/// <summary>The car owner accepts or declines every booking request before the customer can pay.</summary>
public class BookingApprovalTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private async Task<int> NewRequest(int daysAhead)
    {
        var mark = await factory.As(Users.Customer);
        var start = DateTime.Today.AddDays(daysAhead).AddHours(8);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, withDriver = false, start, end = start.AddDays(1),
            acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var b = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("AwaitingApproval", b.GetProperty("status").GetString());
        Assert.False(b.GetProperty("canPay").GetBoolean());
        Assert.True(b.GetProperty("canCancel").GetBoolean());
        return b.GetProperty("id").GetInt32();
    }

    private async Task<Booking> Load(int id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Bookings.AsNoTracking().SingleAsync(b => b.Id == id);
    }

    [Fact]
    public async Task A_new_booking_waits_for_the_owner_and_cannot_be_paid_yet()
    {
        var id = await NewRequest(600);
        var mark = await factory.As(Users.Customer);
        var pay = await mark.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method = "GCash" });
        Assert.Equal(HttpStatusCode.BadRequest, pay.StatusCode);
        Assert.Contains("hasn't accepted", await pay.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_request_holds_the_car_so_nobody_else_can_book_those_dates()
    {
        await NewRequest(610);
        var bea = await factory.As(Users.OtherCustomer);
        var start = DateTime.Today.AddDays(610).AddHours(8);
        var res = await bea.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, withDriver = false, start, end = start.AddDays(1),
            acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
        });
        Assert.NotEqual(HttpStatusCode.Created, res.StatusCode);
    }

    [Fact]
    public async Task After_the_owner_accepts_the_customer_can_pay_and_the_30_minutes_start_then()
    {
        var id = await NewRequest(620);
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/owner/bookings/{id}/accept", null)).StatusCode);

        var approved = await Load(id);
        Assert.Equal(BookingStatus.Pending, approved.Status);
        Assert.NotNull(approved.ApprovedAt);
        Assert.Equal(approved.ApprovedAt!.Value, BookingTimers.PayClockStart(approved));

        // Accepting twice is refused: it is no longer waiting.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsync($"/api/owner/bookings/{id}/accept", null)).StatusCode);

        var mark = await factory.As(Users.Customer);
        var pay = await mark.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method = "GCash" });
        Assert.Equal(HttpStatusCode.OK, pay.StatusCode);
        var paid = await Load(id);
        Assert.Equal(BookingStatus.Confirmed, paid.Status);

        // Checkout in DriveMate records when it was paid and a transaction number, shown on the success page.
        Assert.NotNull(paid.PaidAt);
        Assert.Matches($@"^DM\d{{6}}{id:D7}$", paid.PaymentReference);
        var dto = await pay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(paid.PaymentReference, dto.GetProperty("paymentReference").GetString());
        Assert.Equal(JsonValueKind.Null, dto.GetProperty("ownerPaidOutAt").ValueKind); // DriveMate still holds the money
    }

    [Fact]
    public async Task Accepting_is_logged_and_tells_the_customer_to_pay()
    {
        var id = await NewRequest(660);
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/owner/bookings/{id}/accept", null)).StatusCode);

        var mark = await factory.As(Users.Customer);
        Assert.Contains((await mark.GetFromJsonAsync<JsonElement>("/api/notifications")).EnumerateArray(),
            n => n.GetProperty("title").GetString() == "Booking accepted" && n.GetProperty("bookingId").GetInt32() == id);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.AuditLogs.AnyAsync(l => l.Action == "BookingApproved" && l.Details!.Contains("accepted by the owner")));
    }

    [Fact]
    public async Task The_review_lists_the_checks_and_a_blocked_check_stops_approval()
    {
        var id = await NewRequest(670);
        var maria = await factory.As(Users.Owner);
        var review = await maria.GetFromJsonAsync<JsonElement>($"/api/owner/bookings/{id}/review");
        Assert.True(review.GetProperty("canApprove").GetBoolean());
        var labels = review.GetProperty("checks").EnumerateArray().Select(c => c.GetProperty("label").GetString()).ToList();
        Assert.Contains("ID check", labels);
        Assert.Contains("Driver's licence", labels);
        Assert.Contains("Rental agreement", labels);

        // The licence now runs out before the trip ends: approval is refused.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var mark = await db.Users.SingleAsync(u => u.Email == Users.Customer);
        var ids = await db.UserVerifications.SingleAsync(v => v.UserId == mark.Id);
        var realExpiry = ids.LicenseExpiry;
        ids.LicenseExpiry = DateTime.Today.AddDays(30);
        await db.SaveChangesAsync();
        try
        {
            var blocked = await maria.GetFromJsonAsync<JsonElement>($"/api/owner/bookings/{id}/review");
            Assert.False(blocked.GetProperty("canApprove").GetBoolean());
            Assert.Contains(blocked.GetProperty("checks").EnumerateArray(),
                c => c.GetProperty("label").GetString() == "Driver's licence" && c.GetProperty("level").GetString() == "Blocked");
            Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsync($"/api/owner/bookings/{id}/accept", null)).StatusCode);
        }
        finally
        {
            ids.LicenseExpiry = realExpiry;
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task The_owner_sees_the_request_with_a_deadline_and_cannot_cancel_it_instead()
    {
        var id = await NewRequest(680);
        var maria = await factory.As(Users.Owner);
        var row = (await maria.GetFromJsonAsync<JsonElement>("/api/owner/bookings")).EnumerateArray().Single(b => b.GetProperty("id").GetInt32() == id);
        Assert.Equal("AwaitingApproval", row.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, row.GetProperty("respondBy").ValueKind);
        Assert.False(row.GetProperty("canCancel").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest,
            (await maria.PostAsJsonAsync($"/api/owner/bookings/{id}/cancel", new { reason = "Changed my mind" })).StatusCode);
    }

    [Fact]
    public async Task The_owner_declines_with_a_reason_and_nothing_is_charged()
    {
        var id = await NewRequest(635);
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await maria.PostAsJsonAsync($"/api/owner/bookings/{id}/decline", new { reason = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await maria.PostAsJsonAsync($"/api/owner/bookings/{id}/decline", new { reason = "The car is in the shop that week" })).StatusCode);

        var b = await Load(id);
        Assert.Equal(BookingStatus.Cancelled, b.Status);
        Assert.Equal("Declined by the owner: The car is in the shop that week", b.CancellationReason);
        Assert.Equal(0m, b.CancellationFee);
        Assert.Equal(0m, b.OwnerPenalty);
    }

    [Fact]
    public async Task An_admin_can_still_turn_a_request_down_with_a_reason()
    {
        var id = await NewRequest(630);
        var admin = await factory.As(Users.Admin);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/reject", new { reason = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PostAsJsonAsync($"/api/admin/bookings/{id}/reject", new { reason = "Renter details look incomplete" })).StatusCode);

        var b = await Load(id);
        Assert.Equal(BookingStatus.Cancelled, b.Status);
        Assert.Equal("Not approved by DriveMate: Renter details look incomplete", b.CancellationReason);
        Assert.Equal(0m, b.CancellationFee);
    }

    [Fact]
    public async Task Only_the_car_owner_can_accept_or_decline()
    {
        var id = await NewRequest(640);
        // Another owner can't see or answer Maria's request.
        var ramon = await factory.As(Users.OtherOwner);
        Assert.Equal(HttpStatusCode.NotFound, (await ramon.PostAsync($"/api/owner/bookings/{id}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ramon.GetAsync($"/api/owner/bookings/{id}/review")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ramon.PostAsJsonAsync($"/api/owner/bookings/{id}/decline", new { reason = "Not my car at all" })).StatusCode);
        // Customers, drivers and admins aren't owners.
        foreach (var who in new[] { Users.Customer, Users.Driver, Users.Admin })
        {
            var client = await factory.As(who);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/owner/bookings/{id}/accept", null)).StatusCode);
        }
        Assert.Equal(BookingStatus.AwaitingApproval, (await Load(id)).Status);
    }

    [Fact]
    public async Task Requests_the_owner_does_not_answer_within_24_hours_are_cancelled()
    {
        var id = await NewRequest(650);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notifier = scope.ServiceProvider.GetRequiredService<INotifier>();

        await BookingTimers.ExpireUnreviewedAsync(db, notifier, DateTime.UtcNow.AddHours(23));
        Assert.Equal(BookingStatus.AwaitingApproval, (await Load(id)).Status);

        await BookingTimers.ExpireUnreviewedAsync(db, notifier, DateTime.UtcNow.AddHours(25));
        Assert.Equal(BookingStatus.Cancelled, (await Load(id)).Status);
    }

    [Fact]
    public async Task Paying_tells_the_owner_their_share_and_the_admins_the_split_with_the_15_percent_fee()
    {
        var id = await NewRequest(690);
        var admin = await factory.As(Users.Admin);
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/owner/bookings/{id}/accept", null)).StatusCode);
        var mark = await factory.As(Users.Customer);
        Assert.Equal(HttpStatusCode.OK, (await mark.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method = "Maya" })).StatusCode);

        var b = await Load(id);
        Assert.Equal(PricingService.Payout(b.VehicleCost - b.LongRentalDiscount + b.DistanceFee) + b.DeliveryFee, b.OwnerPayout); // owner gets 85% (distance fee included)

        static async Task<string> Latest(HttpClient c, string title, int id) =>
            (await c.GetFromJsonAsync<JsonElement>("/api/notifications")).EnumerateArray()
                .First(n => n.GetProperty("title").GetString() == title && n.GetProperty("bookingId").GetInt32() == id)
                .GetProperty("body").GetString()!;

        Assert.Contains($"You'll get ₱{b.OwnerPayout:N0} after the trip", await Latest(maria, "Booking paid", id));
        var forAdmin = await Latest(admin, "Payment received", id);
        Assert.Contains($"DriveMate fee ₱{b.PlatformFee:N0}", forAdmin);
        Assert.Contains("(Maya)", forAdmin);
    }
}
