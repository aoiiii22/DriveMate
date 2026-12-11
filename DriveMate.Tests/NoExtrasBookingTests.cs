using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>Booking has no protection plans or promo codes any more: the price is car + driver + hand-over fee.</summary>
public class NoExtrasBookingTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public async Task Plans_and_promo_codes_sent_by_an_old_app_are_ignored()
    {
        var mark = await factory.As(Users.Customer);
        var start = DateTime.Today.AddDays(400).AddHours(8);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, withDriver = false, start, end = start.AddDays(1).AddHours(10),
            acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
            protectionPlan = "Premium", promoCode = "WELCOME10", // no longer used
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var b = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0m, b.GetProperty("protectionCost").GetDecimal());
        Assert.Equal(0m, b.GetProperty("promoDiscount").GetDecimal());
        Assert.Equal(JsonValueKind.Null, b.GetProperty("promoCode").ValueKind);
        Assert.Equal(b.GetProperty("vehicleCost").GetDecimal() - b.GetProperty("longRentalDiscount").GetDecimal()
            + b.GetProperty("distanceFee").GetDecimal(), b.GetProperty("totalPrice").GetDecimal());

        // Clean up so other tests see the same calendar.
        (await mark.PostAsync($"/api/bookings/{b.GetProperty("id").GetInt32()}/cancel", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task The_quote_and_plans_list_have_no_protection_or_promo()
    {
        var start = DateTime.Today.AddDays(30).AddHours(8).ToString("s");
        var end = DateTime.Today.AddDays(32).AddHours(18).ToString("s");
        var q = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId=1&start={start}&end={end}");
        Assert.False(q.TryGetProperty("protectionCost", out _));
        Assert.False(q.TryGetProperty("promoDiscount", out _));
        Assert.Equal(q.GetProperty("subtotal").GetDecimal(), q.GetProperty("total").GetDecimal());

        Assert.Equal(HttpStatusCode.NotFound, (await factory.Anonymous().GetAsync("/api/bookings/plans")).StatusCode);
    }
}
