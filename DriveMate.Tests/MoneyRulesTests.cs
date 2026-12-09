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

/// <summary>Unpaid bookings expire, the cancellation policy, and DriveMate's fee on cash bookings.</summary>
public class MoneyRulesTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    /// <summary>A booking for Bea on Maria's Vios (car ₱4,000, DriveMate fee ₱600, deposit ₱3,000), straight into the database.</summary>
    private async Task<int> AddBooking(BookingStatus status, DateTime start, PaymentMethod? method = null,
        bool paid = false, DateTime? createdAt = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bea = await db.Users.SingleAsync(u => u.Email == Users.OtherCustomer);
        var booking = new Booking
        {
            CustomerId = bea.Id, VehicleId = 1, Status = status, StartDate = start, EndDate = start.AddDays(2),
            PickupLocation = "San Jose City", Destination = "Baguio",
            VehicleCost = 4000, TotalPrice = 4000, OwnerPayout = 3400, PlatformFee = 600,
            SecurityDeposit = 3000, DepositStatus = paid ? DepositStatus.Held : DepositStatus.Unpaid,
            PaymentMethod = method, IsPaid = paid, CreatedAt = createdAt ?? DateTime.UtcNow,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking.Id;
    }

    private async Task<Booking> Load(int id)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Bookings.AsNoTracking().SingleAsync(b => b.Id == id);
    }

    // ---------- Unpaid bookings expire after 30 minutes ----------

    [Fact]
    public async Task An_unpaid_booking_stops_holding_the_car_after_30_minutes()
    {
        var start = DateTime.Today.AddDays(500).AddHours(8);
        var stale = await AddBooking(BookingStatus.Pending, start, createdAt: DateTime.UtcNow.AddMinutes(-31));

        // Someone else can book the same dates straight away.
        var mark = await factory.As(Users.Customer);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, start, end = start.AddDays(1), acceptAgreement = true, acceptTerms = true,
            handover = "OwnerLocation", pickupPlaceId = "nueva-ecija/san-jose-city", pickupDetail = "SM City San Jose",
            destinationPlaceId = "benguet",
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);

        // Paying late is refused and cancels it.
        var bea = await factory.As(Users.OtherCustomer);
        var pay = await bea.PostAsJsonAsync($"/api/bookings/{stale}/pay", new { method = "GCash" });
        Assert.Equal(HttpStatusCode.BadRequest, pay.StatusCode);
        Assert.Contains("30 minutes", await pay.Content.ReadAsStringAsync());
        Assert.Equal(BookingStatus.Cancelled, (await Load(stale)).Status);

        var mine = await res.Content.ReadFromJsonAsync<JsonElement>();
        (await mark.PostAsync($"/api/bookings/{mine.GetProperty("id").GetInt32()}/cancel", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task The_background_job_cancels_only_expired_unpaid_bookings()
    {
        var old = await AddBooking(BookingStatus.Pending, DateTime.Today.AddDays(510), createdAt: DateTime.UtcNow.AddHours(-2));
        var fresh = await AddBooking(BookingStatus.Pending, DateTime.Today.AddDays(520));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await BookingTimers.ExpireUnpaidAsync(db, scope.ServiceProvider.GetRequiredService<INotifier>(), DateTime.UtcNow);
        }

        var expired = await Load(old);
        Assert.Equal(BookingStatus.Cancelled, expired.Status);
        Assert.Contains("30 minutes", expired.CancellationReason);
        Assert.Equal(BookingStatus.Pending, (await Load(fresh)).Status);
    }

    // ---------- Cancellation policy: free until 48 hours before, then 50% ----------

    [Fact]
    public async Task Cancelling_48_hours_or_more_before_keeps_only_the_payment_fee()
    {
        var id = await AddBooking(BookingStatus.Confirmed, DateTime.Now.AddDays(5), PaymentMethod.GCash, paid: true);
        var bea = await factory.As(Users.OtherCustomer);
        // 2.5% of the ₱4,000 rental paid online (the deposit's fee was paid separately as the deposit handling fee).
        Assert.Equal(100m, (await bea.GetFromJsonAsync<JsonElement>($"/api/bookings/{id}")).GetProperty("cancelFeeNow").GetDecimal());

        (await bea.PostAsync($"/api/bookings/{id}/cancel", null)).EnsureSuccessStatusCode();
        var b = await Load(id);
        Assert.Equal(100m, b.CancellationFee);
        Assert.Equal(0m, b.OwnerPayout);            // the owner gets nothing from a free cancel...
        Assert.Equal(100m, b.PlatformFee);          // ...DriveMate only gets back the fee it paid
        Assert.Equal(DepositStatus.Refunded, b.DepositStatus);
        Assert.Contains("payment company", b.CancellationReason);
    }

    [Theory]
    [InlineData(PaymentMethod.Maya, 100)]          // the rental (the deposit has its own handling fee)
    [InlineData(PaymentMethod.Card, 100)]          // the deposit is only held on the card, not charged
    [InlineData(PaymentMethod.CashOnPickup, 15)]   // only the ₱600 booking fee went online
    public void The_free_cancel_fee_is_on_what_was_paid_online(PaymentMethod method, decimal fee)
    {
        var now = new DateTime(2027, 1, 10, 8, 0, 0);
        var paid = CancellationPolicy.PaidOnline(method, 4000m, 600m);
        Assert.Equal(fee, CancellationPolicy.Split(BookingStatus.Confirmed, method, now.AddDays(5), 4000m, 0m, 600m, paid, now)!.Kept);
        // Not paid yet: nothing to keep.
        Assert.Null(CancellationPolicy.Split(BookingStatus.Pending, null, now.AddDays(5), 4000m, 0m, 600m, 0m, now));
    }

    [Fact]
    public async Task Cancelling_late_keeps_half_and_still_pays_the_owner()
    {
        var id = await AddBooking(BookingStatus.Confirmed, DateTime.Now.AddHours(20), PaymentMethod.GCash, paid: true);
        var bea = await factory.As(Users.OtherCustomer);
        Assert.Equal(2000m, (await bea.GetFromJsonAsync<JsonElement>($"/api/bookings/{id}")).GetProperty("cancelFeeNow").GetDecimal());

        (await bea.PostAsync($"/api/bookings/{id}/cancel", null)).EnsureSuccessStatusCode();
        var b = await Load(id);
        Assert.Equal(BookingStatus.Cancelled, b.Status);
        Assert.Equal(2000m, b.CancellationFee);     // 50% of ₱4,000
        Assert.Equal(1700m, b.OwnerPayout);         // owner's 85% of what was kept
        Assert.Equal(300m, b.PlatformFee);          // DriveMate's 15%
        Assert.Equal(DepositStatus.Refunded, b.DepositStatus); // the deposit always comes back

        // It shows in the owner's earnings and the admin's profit.
        var earnings = await (await factory.As(Users.Owner)).GetFromJsonAsync<JsonElement>("/api/owner/earnings");
        Assert.True(earnings.GetProperty("earned").GetDecimal() >= 1700m);
    }

    // ---------- Shares: owners keep 85% of the car cost, drivers keep 90% of the driver cost ----------

    [Fact]
    public void Drivers_keep_90_percent_and_owners_keep_85_percent()
    {
        // 1 day: car ₱2,500 + driver ₱500.
        var start = new DateTime(2027, 1, 10, 8, 0, 0);
        var q = PricingService.Quote(2500m, 500m, start, start.AddDays(1));
        Assert.Equal(2125m, q.OwnerPayout);   // 85% of 2,500
        Assert.Equal(450m, q.DriverPayout);   // 90% of 500
        Assert.Equal(425m, q.PlatformFee);    // 375 + 50
    }

    [Fact]
    public void A_late_cancel_pays_the_driver_90_percent_of_their_kept_half()
    {
        var now = new DateTime(2027, 1, 10, 8, 0, 0);
        // Car ₱4,000 + driver ₱1,000, cancelled 20 hours before: half of each is kept.
        var split = CancellationPolicy.Split(BookingStatus.Confirmed, PaymentMethod.GCash, now.AddHours(20),
            4000m, 1000m, 650m, 5000m, now)!;
        Assert.Equal(2500m, split.Kept);
        Assert.Equal(1700m, split.OwnerPayout);   // 85% of 2,000
        Assert.Equal(450m, split.DriverPayout);   // 90% of 500
        Assert.Equal(350m, split.PlatformFee);    // 300 + 50
    }

    [Fact]
    public async Task Cancelling_a_cash_booking_late_keeps_only_the_booking_fee()
    {
        var id = await AddBooking(BookingStatus.Confirmed, DateTime.Now.AddHours(20), PaymentMethod.CashOnPickup);
        var bea = await factory.As(Users.OtherCustomer);
        (await bea.PostAsync($"/api/bookings/{id}/cancel", null)).EnsureSuccessStatusCode();
        var b = await Load(id);
        Assert.Equal(600m, b.CancellationFee);
        Assert.Equal(0m, b.OwnerPayout);
        Assert.Equal(600m, b.PlatformFee);
    }

    [Fact]
    public async Task Unpaid_bookings_can_always_be_cancelled_for_free()
    {
        var id = await AddBooking(BookingStatus.Pending, DateTime.Now.AddHours(20));
        var bea = await factory.As(Users.OtherCustomer);
        (await bea.PostAsync($"/api/bookings/{id}/cancel", null)).EnsureSuccessStatusCode();
        Assert.Equal(0m, (await Load(id)).CancellationFee);
    }

    // ---------- Cash on pick-up: DriveMate's fee is paid online ----------

    [Fact]
    public async Task Cash_bookings_pay_the_booking_fee_online_and_the_owner_collects_the_rest()
    {
        var id = await AddBooking(BookingStatus.Pending, DateTime.Today.AddDays(530));
        var bea = await factory.As(Users.OtherCustomer);
        var paid = await (await bea.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method = "CashOnPickup" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Confirmed", paid.GetProperty("status").GetString());
        Assert.False(paid.GetProperty("isPaid").GetBoolean());       // the rental isn't paid yet
        Assert.Equal(600m, paid.GetProperty("bookingFee").GetDecimal()); // paid online now

        var mine = await (await factory.As(Users.Owner)).GetFromJsonAsync<List<JsonElement>>("/api/owner/bookings");
        var row = mine!.Single(x => x.GetProperty("id").GetInt32() == id);
        Assert.Equal(4000m - 600m + 3000m, row.GetProperty("cashToCollect").GetDecimal());
    }

    // ---------- The rule itself ----------

    [Theory]
    [InlineData(72, 100)]    // 3 days before: free, minus the payment fee
    [InlineData(48, 100)]    // exactly 48 hours: still free
    [InlineData(47, 2000)]   // under 48 hours: 50% of the car
    [InlineData(1, 2000)]
    public void Policy_draws_the_line_at_48_hours(int hoursBefore, decimal expected)
    {
        var now = new DateTime(2027, 1, 10, 8, 0, 0);
        Assert.Equal(expected, CancellationPolicy.Split(BookingStatus.Confirmed, PaymentMethod.GCash,
            now.AddHours(hoursBefore), 4000m, 0m, 600m, 4000m, now)!.Kept);
    }
}
