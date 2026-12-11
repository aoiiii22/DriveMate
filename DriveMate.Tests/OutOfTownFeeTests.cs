using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Services;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>Driver trips leaving Nueva Ecija add ₱500 a day for the driver's meals and lodging.</summary>
public class OutOfTownFeeTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private const int Vios = 1;
    private const int Paolo = 1; // driver id

    // 2 days: today+40 08:00 → today+41 18:00
    private static readonly string Start = DateTime.Today.AddDays(40).AddHours(8).ToString("s");
    private static readonly string End = DateTime.Today.AddDays(41).AddHours(18).ToString("s");

    private Task<JsonElement> QuoteAsync(string extra) => factory.Anonymous()
        .GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={Vios}&start={Start}&end={End}{extra}");

    [Fact]
    public async Task Driver_trip_outside_Nueva_Ecija_adds_the_fee_per_day()
    {
        var q = await QuoteAsync($"&driverId={Paolo}&destinationPlaceId=benguet");
        var days = q.GetProperty("days").GetInt32();
        Assert.Equal(PricingService.OutOfTownFeePerDay * days, q.GetProperty("outOfTownFee").GetDecimal());
        Assert.Equal(q.GetProperty("vehicleCost").GetDecimal() - q.GetProperty("longRentalDiscount").GetDecimal()
            + q.GetProperty("distanceFee").GetDecimal() + q.GetProperty("driverCost").GetDecimal() + q.GetProperty("outOfTownFee").GetDecimal(),
            q.GetProperty("total").GetDecimal());
    }

    [Theory]
    [InlineData("&driverId=1&destinationPlaceId=nueva-ecija/science-city-of-munoz")] // driver, stays in Nueva Ecija
    [InlineData("&destinationPlaceId=benguet")]                                              // self-drive, far away
    [InlineData("&driverId=1")]                                                              // no destination picked yet
    public async Task No_fee_for_local_or_self_drive_trips(string extra)
    {
        var q = await QuoteAsync(extra);
        Assert.Equal(0m, q.GetProperty("outOfTownFee").GetDecimal());
    }

    [Fact]
    public void The_fee_goes_to_the_driver_and_does_not_change_DriveMate_profit()
    {
        var start = DateTime.Today.AddDays(10).AddHours(8);
        var end = start.AddDays(2);
        var local = PricingService.Quote(2000m, 1000m, start, end);
        var away = PricingService.Quote(2000m, 1000m, start, end, outOfTown: true);

        Assert.Equal(PricingService.OutOfTownFeePerDay * away.Days, away.OutOfTownFee);
        Assert.Equal(local.Total + away.OutOfTownFee, away.Total);
        Assert.Equal(local.DriverPayout + away.OutOfTownFee, away.DriverPayout);
        Assert.Equal(local.PlatformFee, away.PlatformFee);
        Assert.Equal(local.OwnerPayout, away.OwnerPayout);
    }

    [Fact]
    public async Task Booking_saves_the_fee()
    {
        var mark = await factory.As(Users.Customer);
        var start = DateTime.Today.AddDays(420).AddHours(8);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = Vios, withDriver = true, driverId = Paolo, start, end = start.AddDays(1).AddHours(10),
            acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var b = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(b.GetProperty("outOfTownFee").GetDecimal() > 0);

        (await mark.PostAsync($"/api/bookings/{b.GetProperty("id").GetInt32()}/cancel", null)).EnsureSuccessStatusCode();
    }
}
