using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>Venture deck features on car listings: the Nueva Ecija demo data, "Verified owner" and "Featured" (advertising).</summary>
public class ListingTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private static async Task<List<JsonElement>> Cars(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/vehicles{query}")).EnumerateArray().ToList();

    [Fact]
    public async Task All_cars_are_in_San_Jose_City_with_no_airport_pick_up()
    {
        var cars = await Cars(factory.Anonymous());
        Assert.Equal(10, cars.Count); // 9 from the two demo owners + Leo (owner and driver)
        Assert.All(cars, c => Assert.Equal("San Jose City, Nueva Ecija", c.GetProperty("location").GetString()));
        Assert.All(cars, c => Assert.False(c.GetProperty("offersAirport").GetBoolean()));
        Assert.Equal(10, (await Cars(factory.Anonymous(), "?location=San%20Jose%20City")).Count);
    }

    [Fact]
    public async Task Cars_of_approved_owners_show_verified_owner()
    {
        var cars = await Cars(factory.Anonymous());
        Assert.All(cars, c => Assert.True(c.GetProperty("ownerVerified").GetBoolean()));
        var detail = await factory.Anonymous().GetFromJsonAsync<JsonElement>("/api/vehicles/1");
        Assert.True(detail.GetProperty("ownerVerified").GetBoolean());
    }

    [Fact]
    public async Task Featured_cars_come_first_only_in_the_recommended_sort()
    {
        var recommended = await Cars(factory.Anonymous());
        var featuredCount = recommended.Count(c => c.GetProperty("isFeatured").GetBoolean());
        Assert.True(featuredCount >= 1);
        // Recommended: every featured car is before every other car.
        Assert.All(recommended.Take(featuredCount), c => Assert.True(c.GetProperty("isFeatured").GetBoolean()));

        // Lowest price stays a pure price order.
        var prices = (await Cars(factory.Anonymous(), "?sort=price")).Select(c => c.GetProperty("pricePerDay").GetDecimal()).ToList();
        Assert.Equal(prices.Order().ToList(), prices);
    }

    [Fact]
    public async Task Only_admins_can_feature_a_car_and_it_is_logged()
    {
        var owner = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsync("/api/admin/featured/2", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Anonymous().PostAsync("/api/admin/featured/2", null)).StatusCode);

        var admin = await factory.As(Users.Admin);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync("/api/admin/featured/2", null)).StatusCode);
        var city = (await Cars(factory.Anonymous())).Single(c => c.GetProperty("id").GetInt32() == 2);
        Assert.True(city.GetProperty("isFeatured").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/admin/featured/2")).StatusCode);
        city = (await Cars(factory.Anonymous())).Single(c => c.GetProperty("id").GetInt32() == 2);
        Assert.False(city.GetProperty("isFeatured").GetBoolean());

        var audit = await (await factory.As(Users.SuperAdmin)).GetFromJsonAsync<JsonElement>("/api/superadmin/audit");
        Assert.Contains("CarFeatured", audit.ToString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/admin/featured/9999", null)).StatusCode);
    }
}
