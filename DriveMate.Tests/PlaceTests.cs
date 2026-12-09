using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Services;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>The shared place list (frontend/src/data/places.json) and how bookings use it.</summary>
public class PlaceTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private const int Vios = 1; // Maria's Toyota Vios in San Jose City: offers delivery

    private static readonly PlaceCatalog Catalog = PlaceCatalog.Load();

    // ---------- The list itself ----------

    [Fact]
    public void List_has_all_82_provinces_split_by_island_group()
    {
        var provinces = Catalog.All.Where(p => p.Kind == "province").ToList();
        Assert.Equal(82, provinces.Count);
        Assert.Equal(38, provinces.Count(p => p.IslandGroup == "Luzon"));
        Assert.Equal(16, provinces.Count(p => p.IslandGroup == "Visayas"));
        Assert.Equal(28, provinces.Count(p => p.IslandGroup == "Mindanao"));
        Assert.Equal(18, Catalog.All.Select(p => p.Region).Distinct().Count());
    }

    [Fact]
    public void List_has_Metro_Manila_and_Nueva_Ecija_and_starts_with_San_Jose_City()
    {
        Assert.Equal(17, Catalog.All.Count(p => p.Province == "Metro Manila"));
        Assert.Equal(32, Catalog.All.Count(p => p.Province == "Nueva Ecija" && p.Kind != "province"));
        Assert.Equal("nueva-ecija/san-jose-city", Catalog.All[0].Id);
        Assert.Equal(Catalog.All.Count, Catalog.All.Select(p => p.Id).Distinct().Count()); // ids are unique
        Assert.All(Catalog.All, p => Assert.Contains(p.IslandGroup, new[] { "Luzon", "Visayas", "Mindanao" }));
    }

    [Fact]
    public void Recent_changes_are_in_the_list()
    {
        Assert.Equal("Zamboanga Peninsula", Catalog.Find("sulu")!.Region);              // EO 91 (2025)
        Assert.Equal("Negros Island Region", Catalog.Find("negros-occidental")!.Region); // RA 12000 (2024)
        Assert.NotNull(Catalog.Find("maguindanao-del-norte"));                           // RA 11550 (2022)
        Assert.NotNull(Catalog.Find("maguindanao-del-sur"));
        Assert.Null(Catalog.Find("maguindanao"));
    }

    // ---------- Bookings ----------

    /// <summary>A self-drive booking of the Vios. Each test uses its own dates so they never clash.</summary>
    private static object Booking(int dayOffset, string handover, string? pickupPlaceId, string? destinationPlaceId, string? pickupDetail = null) => new
    {
        vehicleId = Vios,
        withDriver = false,
        start = DateTime.Today.AddDays(dayOffset).AddHours(8),
        end = DateTime.Today.AddDays(dayOffset + 1).AddHours(18),
        acceptAgreement = true, acceptTerms = true,
        handover,
        pickupPlaceId,
        pickupDetail,
        destinationPlaceId,
    };

    [Fact]
    public async Task Booking_saves_place_ids_and_readable_text()
    {
        var client = await factory.As(Users.Customer);
        var res = await client.PostAsJsonAsync("/api/bookings", Booking(200, "OwnerLocation",
            pickupPlaceId: "nueva-ecija/san-jose-city", destinationPlaceId: "nueva-ecija/science-city-of-munoz",
            pickupDetail: "  SM City San Jose, main entrance "));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SM City San Jose, main entrance, San Jose City, Nueva Ecija", body.GetProperty("pickupLocation").GetString());
        Assert.Equal("Science City of Muñoz, Nueva Ecija", body.GetProperty("destination").GetString());
    }

    [Fact]
    public async Task Meeting_points_are_in_San_Jose_City_only()
    {
        var client = await factory.As(Users.Customer);
        var elsewhere = await client.PostAsJsonAsync("/api/bookings", Booking(230, "OwnerLocation",
            pickupPlaceId: "nueva-ecija/cabanatuan-city", destinationPlaceId: "benguet"));
        Assert.Equal(HttpStatusCode.BadRequest, elsewhere.StatusCode);

        var cityHall = await client.PostAsJsonAsync("/api/bookings", Booking(232, "OwnerLocation",
            pickupPlaceId: "nueva-ecija/san-jose-city", destinationPlaceId: "benguet", pickupDetail: "San Jose City Hall"));
        Assert.Equal(HttpStatusCode.Created, cityHall.StatusCode);
        var body = await cityHall.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("San Jose City Hall, San Jose City, Nueva Ecija", body.GetProperty("pickupLocation").GetString());

        // Delivery is in San Jose City only too, and there's no airport pick-up.
        var delivery = await client.PostAsJsonAsync("/api/bookings", Booking(234, "Delivery",
            pickupPlaceId: "nueva-ecija/cabanatuan-city", destinationPlaceId: "benguet", pickupDetail: "45 Burgos Ave."));
        Assert.Equal(HttpStatusCode.BadRequest, delivery.StatusCode);
        var airport = await client.PostAsJsonAsync("/api/bookings", Booking(236, "Airport",
            pickupPlaceId: null, destinationPlaceId: "benguet", pickupDetail: "Terminal 3"));
        Assert.Equal(HttpStatusCode.BadRequest, airport.StatusCode);
    }

    [Fact]
    public async Task Owners_cars_are_always_kept_in_San_Jose_City()
    {
        var maria = await factory.As(Users.Owner);
        var res = await maria.PostAsJsonAsync("/api/owner/vehicles", new
        {
            name = "Test car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
            pricePerDay = 1500, plateNumber = "SJC 999", location = "Pasay City, Metro Manila", isAvailable = false,
            airportFee = 800,
        });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        var car = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("San Jose City, Nueva Ecija", car.GetProperty("location").GetString());
        Assert.Equal(JsonValueKind.Null, car.GetProperty("airportFee").ValueKind);
    }

    [Fact]
    public async Task Delivery_needs_a_listed_city_and_a_street_address()
    {
        var client = await factory.As(Users.Customer);
        var noStreet = await client.PostAsJsonAsync("/api/bookings", Booking(210, "Delivery",
            pickupPlaceId: "nueva-ecija/san-jose-city", destinationPlaceId: "benguet"));
        Assert.Equal(HttpStatusCode.BadRequest, noStreet.StatusCode);

        var ok = await client.PostAsJsonAsync("/api/bookings", Booking(212, "Delivery",
            pickupPlaceId: "nueva-ecija/san-jose-city", destinationPlaceId: "benguet", pickupDetail: "123 Rizal St., Brgy. Abar 1st"));
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        var body = await ok.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("123 Rizal St., Brgy. Abar 1st, San Jose City, Nueva Ecija", body.GetProperty("pickupLocation").GetString());
        Assert.Equal("Benguet", body.GetProperty("destination").GetString());
    }

    [Theory]
    [InlineData("nueva-ecija/san-jose-city", "atlantis")]         // unknown destination
    [InlineData("hogwarts", "benguet")]                           // unknown meeting point
    [InlineData(null, "benguet")]                                 // no meeting point
    [InlineData("nueva-ecija/san-jose-city", null)]               // no destination
    [InlineData("nueva-ecija/san-jose-city", "cebu")]             // Visayas: trips stay in Luzon
    [InlineData("nueva-ecija/san-jose-city", "davao-del-sur")]    // Mindanao: trips stay in Luzon
    [InlineData("Nueva Ecija/San Jose City", "benguet")]          // ids are exact, not "close enough"
    public async Task Booking_rejects_places_that_are_not_in_the_list(string? pickupPlaceId, string? destinationPlaceId)
    {
        var client = await factory.As(Users.Customer);
        var res = await client.PostAsJsonAsync("/api/bookings", Booking(220, "OwnerLocation", pickupPlaceId, destinationPlaceId));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Old_free_text_bookings_still_show()
    {
        // Demo bookings were made before the place list: their text is kept and their place ids are empty.
        var client = await factory.As(Users.Customer);
        var mine = await client.GetFromJsonAsync<JsonElement>("/api/bookings/mine");
        Assert.Contains(mine.EnumerateArray(), b => !string.IsNullOrEmpty(b.GetProperty("pickupLocation").GetString()));
    }
}
