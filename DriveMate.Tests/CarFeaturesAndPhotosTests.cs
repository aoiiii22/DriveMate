using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Server.Data;
using DriveMate.Tests.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DriveMate.Tests;

/// <summary>Car features (fixed list), details, and the photo gallery (up to 10 photos, first = cover).</summary>
public class CarFeaturesAndPhotosTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static object Listing(string plate, string[]? features = null) => new
    {
        name = "Test car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
        pricePerDay = 1500, plateNumber = plate, location = "Manila", isAvailable = true, hasInsurance = true, insuranceParticipationFee = 3000,
        features = features ?? [], year = 2021, color = "Blue", engineLiters = 1.5, kmPerLitre = 15,
    };

    /// <summary>Lists a new car for the owner and returns its id.</summary>
    private static async Task<int> NewCar(HttpClient owner, string plate)
    {
        var res = await owner.PostAsJsonAsync("/api/owner/vehicles", Listing(plate));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task<Guid> Upload(HttpClient client)
    {
        var res = await client.PostAsync("/api/files", TestImages.Form(TestImages.Png));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<List<JsonElement>> AddPhoto(HttpClient owner, int carId, Guid fileId)
    {
        var res = await owner.PostAsJsonAsync($"/api/owner/vehicles/{carId}/photos", new { fileId, caption = "Side" });
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<List<JsonElement>>(Json))!;
    }

    private async Task<JsonElement> SearchResult(int carId) =>
        (await factory.Anonymous().GetFromJsonAsync<List<JsonElement>>("/api/vehicles", Json))!
            .Single(c => c.GetProperty("id").GetInt32() == carId);

    [Fact]
    public async Task Only_the_owner_can_change_features_and_photos()
    {
        var maria = await factory.As(Users.Owner);
        var carId = await NewCar(maria, "OWN 1001");
        var photos = await AddPhoto(maria, carId, await Upload(maria));
        var photoId = photos[0].GetProperty("id").GetInt32();

        // Another owner: every change is 404, as if the car didn't exist.
        var ramon = await factory.As(Users.OtherOwner);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ramon.PutAsJsonAsync($"/api/owner/vehicles/{carId}", Listing("OWN 1001", ["Bluetooth"]))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ramon.PostAsJsonAsync($"/api/owner/vehicles/{carId}/photos", new { fileId = await Upload(ramon) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ramon.PutAsJsonAsync($"/api/owner/vehicles/{carId}/photos/order", new { photoIds = new[] { photoId } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ramon.PutAsJsonAsync($"/api/owner/vehicles/{carId}/photos/{photoId}", new { caption = "Mine now" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ramon.DeleteAsync($"/api/owner/vehicles/{carId}/photos/{photoId}")).StatusCode);

        // Customers aren't owners at all (403); logged-out visitors aren't logged in (401).
        var customer = await factory.As(Users.Customer);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.DeleteAsync($"/api/owner/vehicles/{carId}/photos/{photoId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await factory.Anonymous().DeleteAsync($"/api/owner/vehicles/{carId}/photos/{photoId}")).StatusCode);

        // Nothing changed: still Maria's one photo and no features.
        var car = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{carId}", Json);
        Assert.Equal(photoId, car.GetProperty("photos").EnumerateArray().Single().GetProperty("id").GetInt32());
        Assert.Equal("Side", car.GetProperty("photos")[0].GetProperty("caption").GetString());
        Assert.Empty(car.GetProperty("features").EnumerateArray());

        // The owner can.
        Assert.Equal(HttpStatusCode.OK,
            (await maria.PutAsJsonAsync($"/api/owner/vehicles/{carId}", Listing("OWN 1001", ["Bluetooth", "ChildSeat"]))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await maria.DeleteAsync($"/api/owner/vehicles/{carId}/photos/{photoId}")).StatusCode);
    }

    [Fact]
    public async Task Unknown_features_are_rejected_and_known_ones_are_saved_with_the_details()
    {
        var maria = await factory.As(Users.Owner);
        var carId = await NewCar(maria, "FEA 2002");

        foreach (var bad in new[] { "Jetpack", "4", "", "Air Conditioning" })
        {
            var res = await maria.PutAsJsonAsync($"/api/owner/vehicles/{carId}", Listing("FEA 2002", ["Bluetooth", bad]));
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        }
        var car = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{carId}", Json);
        Assert.Empty(car.GetProperty("features").EnumerateArray()); // nothing saved by the bad requests

        // Duplicates are fine (saved once); unticking removes a feature.
        (await maria.PutAsJsonAsync($"/api/owner/vehicles/{carId}", Listing("FEA 2002", ["AirConditioning", "Bluetooth", "bluetooth", "TollTag"])))
            .EnsureSuccessStatusCode();
        (await maria.PutAsJsonAsync($"/api/owner/vehicles/{carId}", Listing("FEA 2002", ["AirConditioning", "Bluetooth"])))
            .EnsureSuccessStatusCode();

        car = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{carId}", Json);
        Assert.Equal(["AirConditioning", "Bluetooth"], car.GetProperty("features").EnumerateArray().Select(f => f.GetString()).Order());
        Assert.Equal(2021, car.GetProperty("year").GetInt32());
        Assert.Equal("Blue", car.GetProperty("color").GetString());
        Assert.Equal(1.5m, car.GetProperty("engineLiters").GetDecimal());
        Assert.Equal(15m, car.GetProperty("kmPerLitre").GetDecimal());

        // A year in the far future is rejected too.
        var future = await maria.PutAsJsonAsync($"/api/owner/vehicles/{carId}",
            new { name = "Test car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline", pricePerDay = 1500,
                plateNumber = "FEA 2002", location = "Manila", year = DateTime.Today.Year + 5 });
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
    }

    [Fact]
    public async Task A_car_holds_at_most_10_photos()
    {
        var maria = await factory.As(Users.Owner);
        var carId = await NewCar(maria, "TEN 3003");
        for (var i = 0; i < 10; i++) await AddPhoto(maria, carId, await Upload(maria));

        var eleventh = await maria.PostAsJsonAsync($"/api/owner/vehicles/{carId}/photos", new { fileId = await Upload(maria) });
        Assert.Equal(HttpStatusCode.BadRequest, eleventh.StatusCode);

        var car = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{carId}", Json);
        Assert.Equal(10, car.GetProperty("photos").GetArrayLength());
    }

    [Fact]
    public async Task A_photo_can_only_be_in_one_gallery()
    {
        var maria = await factory.As(Users.Owner);
        var first = await NewCar(maria, "ONE 4004");
        var second = await NewCar(maria, "ONE 4005");
        var fileId = await Upload(maria);
        await AddPhoto(maria, first, fileId);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await maria.PostAsJsonAsync($"/api/owner/vehicles/{second}/photos", new { fileId })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await maria.PostAsJsonAsync($"/api/owner/vehicles/{first}/photos", new { fileId })).StatusCode);
    }

    [Fact]
    public async Task The_cover_photo_is_shown_in_search_and_follows_reorder_and_remove()
    {
        var maria = await factory.As(Users.Owner);
        var carId = await NewCar(maria, "COV 5005");
        Assert.Equal("/images/vehicles/sedan.svg", (await SearchResult(carId)).GetProperty("imageUrl").GetString());

        await AddPhoto(maria, carId, await Upload(maria));
        await AddPhoto(maria, carId, await Upload(maria));
        var photos = await AddPhoto(maria, carId, await Upload(maria));
        var (a, b, c) = (photos[0], photos[1], photos[2]);
        Assert.Equal(a.GetProperty("url").GetString(), (await SearchResult(carId)).GetProperty("imageUrl").GetString());

        // "Make cover": move the third photo to the front.
        var order = new[] { c, a, b }.Select(p => p.GetProperty("id").GetInt32()).ToArray();
        var reordered = await maria.PutAsJsonAsync($"/api/owner/vehicles/{carId}/photos/order", new { photoIds = order });
        Assert.Equal(HttpStatusCode.OK, reordered.StatusCode);
        Assert.Equal(c.GetProperty("url").GetString(), (await SearchResult(carId)).GetProperty("imageUrl").GetString());
        var detail = await factory.Anonymous().GetFromJsonAsync<JsonElement>($"/api/vehicles/{carId}", Json);
        Assert.Equal(order, detail.GetProperty("photos").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()));

        // The order must list exactly this car's photos.
        var bad = await maria.PutAsJsonAsync($"/api/owner/vehicles/{carId}/photos/order", new { photoIds = order.Take(2) });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        // Removing the cover makes the next photo the cover, and the file stops being served.
        Assert.Equal(HttpStatusCode.OK, (await maria.DeleteAsync($"/api/owner/vehicles/{carId}/photos/{order[0]}")).StatusCode);
        Assert.Equal(a.GetProperty("url").GetString(), (await SearchResult(carId)).GetProperty("imageUrl").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await factory.Anonymous().GetAsync(c.GetProperty("url").GetString())).StatusCode);

        // No photos left: back to the drawing.
        foreach (var id in order.Skip(1)) (await maria.DeleteAsync($"/api/owner/vehicles/{carId}/photos/{id}")).EnsureSuccessStatusCode();
        Assert.Equal("/images/vehicles/sedan.svg", (await SearchResult(carId)).GetProperty("imageUrl").GetString());
    }

    [Fact]
    public async Task Search_can_filter_by_features()
    {
        var anon = factory.Anonymous();
        var all = (await anon.GetFromJsonAsync<List<JsonElement>>("/api/vehicles", Json))!;
        var childSeat = (await anon.GetFromJsonAsync<List<JsonElement>>("/api/vehicles?features=ChildSeat", Json))!;
        var both = (await anon.GetFromJsonAsync<List<JsonElement>>("/api/vehicles?features=ChildSeat&features=LeatherSeats", Json))!;

        Assert.NotEmpty(childSeat);
        Assert.True(childSeat.Count < all.Count);
        Assert.Contains(childSeat, c => c.GetProperty("name").GetString()!.Contains("Fortuner"));
        Assert.DoesNotContain(childSeat, c => c.GetProperty("name").GetString()!.Contains("Vios"));
        Assert.All(both, c => Assert.Contains(c.GetProperty("id").GetInt32(), childSeat.Select(x => x.GetProperty("id").GetInt32())));
        Assert.Contains(both, c => c.GetProperty("name").GetString()!.Contains("Montero")); // Montero has leather; Fortuner doesn't
        Assert.DoesNotContain(both, c => c.GetProperty("name").GetString()!.Contains("Fortuner"));

        Assert.Equal(HttpStatusCode.BadRequest, (await anon.GetAsync("/api/vehicles?features=Jetpack")).StatusCode);
    }

    [Fact]
    public async Task Demo_cars_have_galleries_details_and_features()
    {
        var anon = factory.Anonymous();
        // Other tests in this class list "Test car"s in the same database; only the 10 demo cars are checked (9 + Leo's).
        var demoCars = (await anon.GetFromJsonAsync<List<JsonElement>>("/api/vehicles", Json))!
            .Where(c => c.GetProperty("name").GetString() != "Test car").ToList();
        Assert.Equal(10, demoCars.Count);
        foreach (var summary in demoCars)
        {
            var car = await anon.GetFromJsonAsync<JsonElement>($"/api/vehicles/{summary.GetProperty("id").GetInt32()}", Json);
            var photos = car.GetProperty("photos").EnumerateArray().ToList();
            Assert.InRange(photos.Count, 3, 5);
            Assert.Equal(summary.GetProperty("imageUrl").GetString(), photos[0].GetProperty("url").GetString()); // cover in search
            Assert.All(photos, p => Assert.StartsWith("/images/cars/", p.GetProperty("url").GetString()));
            Assert.All(photos, p => Assert.False(string.IsNullOrEmpty(p.GetProperty("caption").GetString())));
            Assert.NotEmpty(car.GetProperty("features").EnumerateArray());
            Assert.True(car.GetProperty("year").GetInt32() > 2000);
        }
    }

    /// <summary>
    /// An old database (before this feature) is upgraded by the migration: a car's existing photo becomes
    /// its cover, and a car that only had the placeholder drawing gets no gallery photo.
    /// </summary>
    [Fact]
    public async Task Migration_keeps_existing_photos_as_the_cover()
    {
        var path = Path.Combine(Path.GetTempPath(), $"drivemate-migration-{Guid.NewGuid():N}.db");
        try
        {
            await using var connection = new SqliteConnection($"Data Source={path}");
            await connection.OpenAsync(); // one open connection, so the PRAGMA below stays in effect
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
            await using var db = new AppDbContext(options);

            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261205055333_AddSupportMessages"); // the version just before this feature

            var photoId = Guid.NewGuid();
            await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;"); // skip creating a user and stored file
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO Vehicles (Id, OwnerId, Name, Type, Seats, Transmission, FuelType, PricePerDay, ImageUrl, PhotoId,
                    PlateNumber, Location, IsAvailable, Rating, RatingCount)
                VALUES (1, 'u1', 'Old upload car', 'Sedan', 5, 'Automatic', 'Gasoline', 1500, {0}, {1}, 'OLD 1', 'Manila', 1, 0, 0),
                       (2, 'u1', 'Old demo car', 'SUV', 7, 'Automatic', 'Diesel', 2500, '/images/cars/toyota-fortuner.jpg', NULL, 'OLD 2', 'Manila', 1, 0, 0),
                       (3, 'u1', 'Old placeholder car', 'Van', 12, 'Manual', 'Diesel', 3000, '/images/vehicles/van.svg', NULL, 'OLD 3', 'Manila', 1, 0, 0);
                """, $"/api/files/{photoId}", photoId.ToString().ToUpperInvariant());

            await migrator.MigrateAsync(); // upgrade to the latest version

            var photos = await db.VehiclePhotos.AsNoTracking().OrderBy(p => p.VehicleId).ToListAsync();
            Assert.Equal([1, 2], photos.Select(p => p.VehicleId));
            Assert.All(photos, p => Assert.Equal(0, p.Position));
            Assert.Equal($"/api/files/{photoId}", photos[0].Url);
            Assert.Equal(photoId, photos[0].FileId);
            Assert.Equal("/images/cars/toyota-fortuner.jpg", photos[1].Url);
            Assert.Null(photos[1].FileId);
            Assert.Equal("Old upload car", (await db.Vehicles.AsNoTracking().FirstAsync(v => v.Id == 1)).Name); // old rows still load
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
