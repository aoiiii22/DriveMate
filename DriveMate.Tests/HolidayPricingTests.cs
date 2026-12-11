using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>
/// Holiday pricing: DriveMate's fixed peak dates, and each owner chooses per car whether to charge 10/20/30% more on them.
/// Only the rental days that start on a peak date cost more.
/// </summary>
public class HolidayPricingTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Theory]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2028, 4, 16)]
    public void Easter_is_calculated_for_each_year(int year, int month, int day) =>
        Assert.Equal(new DateOnly(year, month, day), HolidayCalendar.EasterSunday(year));

    [Fact]
    public void Peak_dates_cover_christmas_to_new_year_holy_week_and_all_saints()
    {
        Assert.True(HolidayCalendar.IsPeak(new DateOnly(2026, 12, 20)));
        Assert.True(HolidayCalendar.IsPeak(new DateOnly(2027, 1, 2)));
        Assert.False(HolidayCalendar.IsPeak(new DateOnly(2027, 1, 3)));
        Assert.False(HolidayCalendar.IsPeak(new DateOnly(2026, 12, 19)));
        Assert.True(HolidayCalendar.IsPeak(new DateOnly(2027, 3, 24)));  // Holy Wednesday 2027
        Assert.False(HolidayCalendar.IsPeak(new DateOnly(2027, 3, 23)));
        Assert.True(HolidayCalendar.IsPeak(new DateOnly(2027, 11, 1)));
    }

    [Fact]
    public void Only_rental_days_on_peak_dates_cost_more()
    {
        // Dec 18 → Dec 22, 8 AM: 4 days, of which Dec 20 and Dec 21 start on peak dates.
        var q = PricingService.Quote(2000m, null, new DateTime(2027, 12, 18, 8, 0, 0), new DateTime(2027, 12, 22, 8, 0, 0), holidayPercent: 20);
        Assert.Equal(2, q.PeakDays);
        Assert.Equal(800m, q.HolidaySurcharge);              // 2 days × ₱2,000 × 20%
        Assert.Equal(4 * 2000m + 800m, q.VehicleCost);       // the extra is part of the car cost
        Assert.Equal(PricingService.Payout(8800m), q.OwnerPayout); // so the owner gets 85% of it too

        var off = PricingService.Quote(2000m, null, new DateTime(2027, 12, 18, 8, 0, 0), new DateTime(2027, 12, 22, 8, 0, 0));
        Assert.Equal(0m, off.HolidaySurcharge);
        Assert.Equal(8000m, off.VehicleCost);
    }

    [Fact]
    public async Task Owner_turns_it_on_and_the_quote_and_booking_include_it()
    {
        var owner = await factory.As(Users.Owner);
        var res = await owner.PostAsJsonAsync("/api/owner/vehicles", Listing("HOL " + Random.Shared.Next(1000, 9999), 30));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var car = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(30, car.GetProperty("holidayPercent").GetInt32());
        var id = car.GetProperty("id").GetInt32();

        // Dec 30 → Jan 4 next year: Dec 30, 31, Jan 1, 2 are peak; Jan 3 is not.
        var year = DateTime.Today.Year + 1;
        var (start, end) = ($"{year}-12-30T08:00:00", $"{year + 1}-01-04T08:00:00");
        var q = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/bookings/quote?vehicleId={id}&start={start}&end={end}");
        Assert.Equal(4, q.GetProperty("peakDays").GetInt32());
        Assert.Equal(4 * 1500m * 0.3m, q.GetProperty("holidaySurcharge").GetDecimal());
        Assert.Equal(5 * 1500m + 1800m, q.GetProperty("vehicleCost").GetDecimal());

        var detail = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{id}");
        Assert.Equal(30, detail.GetProperty("holidayPercent").GetInt32());
        var peaks = await factory.Anonymous().GetFromJsonAsync<JsonElement>("/api/vehicles/peak-dates");
        Assert.NotEqual(0, peaks.GetArrayLength());
    }

    [Fact]
    public async Task Only_off_10_20_or_30_percent_is_allowed()
    {
        var owner = await factory.As(Users.Owner);
        var res = await owner.PostAsJsonAsync("/api/owner/vehicles", Listing("HOL " + Random.Shared.Next(1000, 9999), 50));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public void Extra_days_on_peak_dates_get_the_bookings_holiday_rate()
    {
        // Booked Dec 15 → Dec 19 (no peak days) at +20%: extending 2 days lands on Dec 19 (normal) and Dec 20 (peak).
        var start = new DateTime(2027, 12, 15, 8, 0, 0);
        var b = new Booking { StartDate = start, EndDate = start.AddDays(4), VehicleCost = 4 * 2000m, HolidayPercent = 20 };
        var e = TripExtensionService.Price(b, 2);
        Assert.Equal(400m, e.HolidaySurcharge);
        Assert.Equal(2 * 2000m + 400m, e.VehicleCost);
    }

    private static object Listing(string plate, int holidayPercent) => new
    {
        name = "Holiday car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
        pricePerDay = 1500, plateNumber = plate, location = "San Jose City", isAvailable = true, hasInsurance = true,
        insuranceParticipationFee = 3000, features = Array.Empty<string>(), holidayPercent,
    };
}
