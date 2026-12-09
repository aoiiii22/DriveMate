using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Tests;

/// <summary>Maya and bank transfer, and the owner's itemised charges when settling the deposit.</summary>
public class PaymentTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    /// <summary>A booking for Bea on Maria's Vios (₱3,000 deposit), straight into the database.</summary>
    private async Task<int> AddBooking(BookingStatus status, DepositStatus deposit)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bea = await db.Users.SingleAsync(u => u.Email == Users.OtherCustomer);
        var booking = new Booking
        {
            CustomerId = bea.Id, VehicleId = 1, Status = status,
            StartDate = DateTime.Today.AddDays(-3), EndDate = DateTime.Today.AddDays(-1),
            PickupLocation = "San Jose City", Destination = "Baguio",
            TotalPrice = 3600, SecurityDeposit = 3000, DepositStatus = deposit,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking.Id;
    }

    [Theory]
    [InlineData("Maya")]
    [InlineData("BankTransfer")]
    public async Task Maya_and_bank_transfer_pay_now_and_hold_the_deposit(string method)
    {
        var id = await AddBooking(BookingStatus.Pending, DepositStatus.Unpaid);
        var bea = await factory.As(Users.OtherCustomer);

        var res = await bea.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var b = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(method, b.GetProperty("paymentMethod").GetString());
        Assert.True(b.GetProperty("isPaid").GetBoolean());
        Assert.Equal("Held", b.GetProperty("depositStatus").GetString());
        Assert.Equal("Confirmed", b.GetProperty("status").GetString());
        Assert.Equal(75m, b.GetProperty("depositFee").GetDecimal()); // 2.5% of the ₱3,000 deposit
    }

    [Theory]
    [InlineData("Card")]          // the deposit is only held on the card
    [InlineData("CashOnPickup")]  // the deposit is paid to the owner in cash
    public async Task Card_and_cash_have_no_deposit_handling_fee(string method)
    {
        var id = await AddBooking(BookingStatus.Pending, DepositStatus.Unpaid);
        var bea = await factory.As(Users.OtherCustomer);
        var b = await (await bea.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0m, b.GetProperty("depositFee").GetDecimal());
    }

    [Fact]
    public async Task Owner_lists_each_charge_and_the_customer_sees_them()
    {
        var id = await AddBooking(BookingStatus.Completed, DepositStatus.Held);
        var maria = await factory.As(Users.Owner);

        var res = await maria.PostAsJsonAsync($"/api/owner/bookings/{id}/deposit", new
        {
            charges = new[] { new { kind = "Fuel", amount = 500 }, new { kind = "Cleaning", amount = 300 } },
        });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);

        var b = await (await factory.As(Users.OtherCustomer)).GetFromJsonAsync<JsonElement>($"/api/bookings/{id}");
        Assert.Equal("Refunded", b.GetProperty("depositStatus").GetString());
        Assert.Equal(800m, b.GetProperty("depositDeduction").GetDecimal());
        var charges = b.GetProperty("depositCharges").EnumerateArray().ToList();
        Assert.Equal(["Fuel", "Cleaning"], charges.Select(c => c.GetProperty("kind").GetString()));
        Assert.Equal([500m, 300m], charges.Select(c => c.GetProperty("amount").GetDecimal()));

        // The owner sees the same list, and it can't be settled twice.
        var mine = await maria.GetFromJsonAsync<List<JsonElement>>("/api/owner/bookings");
        Assert.Equal(2, mine!.Single(x => x.GetProperty("id").GetInt32() == id).GetProperty("depositCharges").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync($"/api/owner/bookings/{id}/deposit", new { })).StatusCode);
    }

    [Fact]
    public async Task Charges_are_checked()
    {
        var id = await AddBooking(BookingStatus.Completed, DepositStatus.Held);
        var maria = await factory.As(Users.Owner);
        var url = $"/api/owner/bookings/{id}/deposit";

        // More than the deposit.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync(url, new
        {
            charges = new[] { new { kind = "LateReturn", amount = 2000 }, new { kind = "Fuel", amount = 1500 } },
        })).StatusCode);
        // Damage needs a reason.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync(url, new
        {
            charges = new[] { new { kind = "Damage", amount = 1000 } },
        })).StatusCode);
        // Zero or negative amounts aren't charges.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync(url, new
        {
            charges = new[] { new { kind = "Fuel", amount = 0 } },
        })).StatusCode);

        // With a reason it goes through.
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsJsonAsync(url, new
        {
            charges = new[] { new { kind = "Damage", amount = 1000 } }, note = "Scratch on the rear bumper",
        })).StatusCode);
    }

    [Fact]
    public async Task Damage_charges_are_capped_at_the_insurance_participation_fee()
    {
        // The insurance pays for damage; the renter pays at most the car's participation fee.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Vehicles.Where(v => v.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(v => v.InsuranceParticipationFee, 1500m));
        }
        try
        {
            var id = await AddBooking(BookingStatus.Completed, DepositStatus.Held);
            var maria = await factory.As(Users.Owner);
            var url = $"/api/owner/bookings/{id}/deposit";

            // ₱2,000 of damage is within the ₱3,000 deposit, but more than the ₱1,500 participation fee.
            var tooMuch = await maria.PostAsJsonAsync(url, new
            {
                charges = new[] { new { kind = "Damage", amount = 2000 } }, note = "Dent on the door",
            });
            Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
            Assert.Contains("participation fee", await tooMuch.Content.ReadAsStringAsync());

            // Up to the fee, plus other charges, is fine.
            Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsJsonAsync(url, new
            {
                charges = new[] { new { kind = "Damage", amount = 1500 }, new { kind = "Fuel", amount = 500 } }, note = "Dent on the door",
            })).StatusCode);
        }
        finally
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Vehicles.Where(v => v.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(v => v.InsuranceParticipationFee, 3000m));
        }
    }

    [Fact]
    public async Task Old_single_amount_still_works_as_one_other_charge()
    {
        var id = await AddBooking(BookingStatus.Completed, DepositStatus.Held);
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsJsonAsync($"/api/owner/bookings/{id}/deposit",
            new { deduction = 400, note = "Fuel ½ tank short" })).StatusCode);

        var b = await (await factory.As(Users.OtherCustomer)).GetFromJsonAsync<JsonElement>($"/api/bookings/{id}");
        var only = Assert.Single(b.GetProperty("depositCharges").EnumerateArray());
        Assert.Equal("Other", only.GetProperty("kind").GetString());
        Assert.Equal(400m, only.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Unknown_values_get_a_plain_message_not_a_technical_one()
    {
        var id = await AddBooking(BookingStatus.Pending, DepositStatus.Unpaid);
        var bea = await factory.As(Users.OtherCustomer);

        var res = await bea.PostAsJsonAsync($"/api/bookings/{id}/pay", new { method = "Bitcoin" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        var text = await res.Content.ReadAsStringAsync();
        Assert.Contains("payment method you chose", text);
        Assert.DoesNotContain("System.", text);
        Assert.DoesNotContain("could not be converted", text);

        var broken = await bea.PostAsync($"/api/bookings/{id}/pay",
            new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
        Assert.Contains("couldn't be read", await broken.Content.ReadAsStringAsync());

        // Our own messages are untouched.
        var missing = await bea.PostAsJsonAsync($"/api/bookings/{id}/pay", new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("Method", await missing.Content.ReadAsStringAsync());
    }
}
