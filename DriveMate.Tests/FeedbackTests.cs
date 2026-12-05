using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>The NPS and CSAT questions asked with every trip review (venture deck: rating after each trip).</summary>
public class FeedbackTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    /// <summary>The demo customer's completed trip that still waits for a review (Fortuner with a driver).</summary>
    private static async Task<JsonElement> TripToRate(HttpClient customer) =>
        (await customer.GetFromJsonAsync<JsonElement>("/api/bookings/mine")).EnumerateArray().Single(b => b.GetProperty("canReview").GetBoolean());

    [Fact]
    public async Task Review_needs_nps_and_csat_and_keeps_them_private()
    {
        var customer = await factory.As(Users.Customer);
        var trip = await TripToRate(customer);
        var id = trip.GetProperty("id").GetInt32();

        // Without the two questions: refused, with a clear message.
        var missing = await customer.PostAsJsonAsync($"/api/bookings/{id}/review", new { stars = 5, driverStars = 5 });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("recommend DriveMate", await missing.Content.ReadAsStringAsync());

        // Out of range: refused.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await customer.PostAsJsonAsync($"/api/bookings/{id}/review", new { stars = 5, driverStars = 5, nps = 11, csat = 5 })).StatusCode);

        var ok = await customer.PostAsJsonAsync($"/api/bookings/{id}/review", new { stars = 5, driverStars = 4, nps = 10, csat = 4, comment = "Great" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        // The public car page shows the stars and comment, never the private answers.
        var vehicleId = trip.GetProperty("vehicleId").GetInt32();
        var car = await factory.Anonymous().GetStringAsync($"/api/vehicles/{vehicleId}");
        Assert.Contains("Great", car);
        Assert.DoesNotContain("nps", car, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("csat", car, StringComparison.OrdinalIgnoreCase);
    }
}
