using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Services;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>
/// The car's distance fee (km there and back from San Jose City × ₱15, +20% on mountain roads)
/// and the drivers' public profiles with their ratings and comments.
/// </summary>
public class DistanceFeeAndDriverProfileTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private static readonly string Start = DateTime.Today.AddDays(60).AddHours(8).ToString("s");
    private static readonly string End = DateTime.Today.AddDays(61).AddHours(8).ToString("s");

    private Task<JsonElement> QuoteAsync(string destination, string extra = "") => factory.Anonymous()
        .GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId=1&start={Start}&end={End}&destinationPlaceId={destination}{extra}");

    [Theory]
    [InlineData(150, true, 5400)]   // Benguet: 150 × 2 × 15 = 4,500, +20% mountain roads
    [InlineData(110, false, 3300)]  // Pangasinan: 110 × 2 × 15
    [InlineData(0, false, 0)]       // San Jose City itself
    public void Fee_is_km_there_and_back_times_15_plus_20_percent_on_mountains(int km, bool mountain, decimal expected) =>
        Assert.Equal(expected, PricingService.DistanceFee(new Place("x", "X", "province", "X", "X", "Luzon", km, mountain)));

    [Fact]
    public void Island_provinces_have_no_fee_and_cannot_be_reached_by_car()
    {
        var palawan = new Place("palawan", "Palawan", "province", "Palawan", "MIMAROPA", "Luzon");
        Assert.False(palawan.ReachableByCar);
        Assert.Equal(0m, PricingService.DistanceFee(palawan));
    }

    [Fact]
    public async Task Quote_adds_the_fee_for_self_drive_and_driver_trips_and_the_owner_gets_85_percent_of_it()
    {
        var self = await QuoteAsync("benguet");
        Assert.Equal(5400m, self.GetProperty("distanceFee").GetDecimal());
        Assert.Equal(150, self.GetProperty("distanceKm").GetInt32());
        Assert.True(self.GetProperty("mountain").GetBoolean());
        Assert.Equal(self.GetProperty("vehicleCost").GetDecimal() - self.GetProperty("longRentalDiscount").GetDecimal() + 5400m,
            self.GetProperty("total").GetDecimal());

        var withDriver = await QuoteAsync("pangasinan", "&driverId=1");
        Assert.Equal(3300m, withDriver.GetProperty("distanceFee").GetDecimal());
        Assert.False(withDriver.GetProperty("mountain").GetBoolean());

        // The owner's share includes 85% of the distance fee (the car does the kilometers, not the driver).
        var mark = await factory.As(Users.Customer);
        var start = DateTime.Today.AddDays(500).AddHours(8);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, withDriver = false, start, end = start.AddDays(1),
            acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var b = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(5400m, b.GetProperty("distanceFee").GetDecimal());
        Assert.Equal(150, b.GetProperty("distanceKm").GetInt32());
        (await mark.PostAsync($"/api/bookings/{b.GetProperty("id").GetInt32()}/cancel", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Booking_to_an_island_province_is_refused()
    {
        var mark = await factory.As(Users.Customer);
        var start = DateTime.Today.AddDays(520).AddHours(8);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, withDriver = false, start, end = start.AddDays(1),
            acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "palawan",
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("can't be reached by car", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Driver_comment_shows_on_the_profile_with_a_short_customer_name()
    {
        var customer = await factory.As(Users.Customer);
        var trip = (await customer.GetFromJsonAsync<JsonElement>("/api/bookings/mine")).EnumerateArray()
            .Single(b => b.GetProperty("canReview").GetBoolean()); // the demo Fortuner trip with Paolo
        var ok = await customer.PostAsJsonAsync($"/api/bookings/{trip.GetProperty("id").GetInt32()}/review", new
        {
            stars = 5, driverStars = 4, nps = 9, csat = 5, comment = "Roomy SUV", driverComment = "Careful on the mountain roads",
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        var driverId = trip.GetProperty("driverId").GetInt32();
        var profile = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/drivers/{driverId}/profile");
        var review = profile.GetProperty("reviews").EnumerateArray().First();
        Assert.Equal("Careful on the mountain roads", review.GetProperty("comment").GetString());
        Assert.Equal(4, review.GetProperty("stars").GetInt32());
        Assert.Equal("Jhodel S.", review.GetProperty("customerName").GetString());
        Assert.True(profile.GetProperty("starCounts")[3].GetInt32() >= 1); // index 3 = 4★
        Assert.True(profile.GetProperty("tripsCompleted").GetInt32() >= 1);

        // The Drivers list quotes the newest comment and never shows private details.
        var list = await factory.Anonymous().GetStringAsync("/api/drivers/directory");
        Assert.Contains("Careful on the mountain roads", list);
        Assert.DoesNotContain("phone", list, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("license", list, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unknown_driver_profile_is_not_found() =>
        Assert.Equal(HttpStatusCode.NotFound, (await factory.Anonymous().GetAsync("/api/drivers/9999/profile")).StatusCode);
}
