using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests.Security;

/// <summary>
/// IDOR tests ("insecure direct object reference"): a logged-in user changes an id in the URL
/// and tries to reach someone else's booking, car, message, notification or photo.
/// Each test also checks the rightful user DOES get in, so a 404 really means "blocked", not "wrong id".
/// </summary>
public class AccessControlTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private async Task<int> BookingId(string status)
    {
        var client = await factory.As(Users.Customer);
        var all = (await client.GetFromJsonAsync<List<JsonElement>>("/api/bookings/mine", Json))!;
        return all.First(b => b.GetProperty("status").GetString() == status).GetProperty("id").GetInt32();
    }

    private static object Listing(string plate) => new
    {
        name = "Test car", type = "Sedan", seats = 5, transmission = "Automatic", fuelType = "Gasoline",
        pricePerDay = 1500, plateNumber = plate, location = "Manila", isAvailable = true, hasInsurance = true, insuranceParticipationFee = 3000,
    };

    [Fact]
    public async Task Customer_can_read_own_booking()
    {
        var id = await BookingId("Pending");
        var res = await (await factory.As(Users.Customer)).GetAsync($"/api/bookings/{id}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Other_customer_cannot_read_or_change_a_booking()
    {
        var pending = await BookingId("Pending");
        var completed = await BookingId("Completed");
        var bea = await factory.As(Users.OtherCustomer);

        Assert.Equal(HttpStatusCode.NotFound, (await bea.GetAsync($"/api/bookings/{pending}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await bea.PostAsJsonAsync($"/api/bookings/{pending}/pay", new { method = "GCash" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bea.PostAsync($"/api/bookings/{pending}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await bea.PostAsJsonAsync($"/api/bookings/{completed}/review", new { stars = 1, driverStars = 1, nps = 0, csat = 1 })).StatusCode);

        // Still pending: nothing above changed the real booking.
        var after = await (await factory.As(Users.Customer)).GetFromJsonAsync<JsonElement>($"/api/bookings/{pending}", Json);
        Assert.Equal("Pending", after.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Outsiders_cannot_read_or_post_booking_messages_or_inspections()
    {
        var pending = await BookingId("Pending"); // Maria's Honda City, no driver
        foreach (var outsider in new[] { Users.OtherCustomer, Users.OtherOwner, Users.Driver })
        {
            var client = await factory.As(outsider);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/bookings/{pending}/messages")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,
                (await client.PostAsJsonAsync($"/api/bookings/{pending}/messages", new { body = "hi" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/bookings/{pending}/inspections")).StatusCode);
        }

        // The car's owner is part of this booking.
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.OK, (await maria.GetAsync($"/api/bookings/{pending}/messages")).StatusCode);
    }

    [Fact]
    public async Task Other_owner_cannot_manage_someone_elses_car_or_booking()
    {
        var maria = await factory.As(Users.Owner);
        var ramon = await factory.As(Users.OtherOwner);
        var mariasCar = (await maria.GetFromJsonAsync<List<JsonElement>>("/api/owner/vehicles", Json))!.First();
        var carId = mariasCar.GetProperty("id").GetInt32();
        var completed = await BookingId("Completed");

        Assert.Equal(HttpStatusCode.NotFound, (await ramon.PutAsJsonAsync($"/api/owner/vehicles/{carId}", Listing("AAA 111"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ramon.GetAsync($"/api/owner/vehicles/{carId}/calendar?from=2026-01-01&to=2027-12-31")).StatusCode);
        var block = new { start = DateTime.Today.AddDays(60), end = DateTime.Today.AddDays(61), reason = "x" };
        Assert.Equal(HttpStatusCode.NotFound, (await ramon.PostAsJsonAsync($"/api/owner/vehicles/{carId}/blocks", block)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ramon.PostAsJsonAsync($"/api/owner/bookings/{completed}/deposit", new { deduction = 0 })).StatusCode);

        var ramonsBookings = (await ramon.GetFromJsonAsync<List<JsonElement>>("/api/owner/bookings", Json))!;
        Assert.DoesNotContain(ramonsBookings, b => b.GetProperty("id").GetInt32() == completed);

        // Maria's car is unchanged.
        var again = (await maria.GetFromJsonAsync<List<JsonElement>>("/api/owner/vehicles", Json))!
            .First(v => v.GetProperty("id").GetInt32() == carId);
        Assert.Equal(mariasCar.GetProperty("name").GetString(), again.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Driver_cannot_answer_another_drivers_trip()
    {
        var upcoming = await BookingId("Confirmed"); // assigned to Jose
        var mark = await factory.As(Users.Driver);
        Assert.Equal(HttpStatusCode.NotFound, (await mark.PostAsync($"/api/driver/trips/{upcoming}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await mark.PostAsJsonAsync($"/api/driver/trips/{upcoming}/decline", new { reason = "x" })).StatusCode);
    }

    [Fact]
    public async Task Users_cannot_mark_someone_elses_notification_read()
    {
        // A customer message gives Maria (the owner) a notification.
        var pending = await BookingId("Pending");
        var juan = await factory.As(Users.Customer);
        (await juan.PostAsJsonAsync($"/api/bookings/{pending}/messages", new { body = "Is pick-up at 8 AM ok?" })).EnsureSuccessStatusCode();

        var maria = await factory.As(Users.Owner);
        var note = (await maria.GetFromJsonAsync<List<JsonElement>>("/api/notifications", Json))!.First();
        var noteId = note.GetProperty("id").GetInt32();

        var ramon = await factory.As(Users.OtherOwner);
        Assert.Equal(HttpStatusCode.NotFound, (await ramon.PostAsync($"/api/notifications/{noteId}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/notifications/{noteId}/read", null)).StatusCode);
    }

    [Fact]
    public async Task Private_uploads_are_only_visible_to_the_uploader_and_cannot_be_reused()
    {
        var juan = await factory.As(Users.Customer);
        var upload = await juan.PostAsync("/api/files", TestImages.Form(TestImages.Png));
        upload.EnsureSuccessStatusCode();
        var fileId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await juan.GetAsync($"/api/files/{fileId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.Anonymous().GetAsync($"/api/files/{fileId}")).StatusCode);
        var bea = await factory.As(Users.OtherCustomer);
        Assert.Equal(HttpStatusCode.NotFound, (await bea.GetAsync($"/api/files/{fileId}")).StatusCode);

        // Bea can't claim Juan's photo as her ID...
        var beaPhoto = await bea.PostAsync("/api/files", TestImages.Form(TestImages.Png));
        var beaFileId = (await beaPhoto.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var verification = new
        {
            licenseNumber = "N01-23-456789", licenseExpiry = DateTime.Today.AddYears(2),
            licensePhotoId = fileId, idPhotoId = beaFileId,
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await bea.PutAsJsonAsync("/api/verification/me", verification)).StatusCode);

        // ...and Ramon can't publish it as a car photo (that would make it public).
        var ramon = await factory.As(Users.OtherOwner);
        var ramonsCar = (await ramon.GetFromJsonAsync<List<JsonElement>>("/api/owner/vehicles", Json))!.First().GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.BadRequest,
            (await ramon.PostAsJsonAsync($"/api/owner/vehicles/{ramonsCar}/photos", new { fileId })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.Anonymous().GetAsync($"/api/files/{fileId}")).StatusCode);
    }

    [Fact]
    public async Task Cannot_upload_trip_photos_to_someone_elses_booking()
    {
        var pending = await BookingId("Pending");
        var bea = await factory.As(Users.OtherCustomer);
        var res = await bea.PostAsync("/api/files", TestImages.Form(TestImages.Png, bookingId: pending));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Theory]
    [InlineData(Users.Customer, "/api/admin/verifications")]
    [InlineData(Users.Customer, "/api/admin/partners")]
    [InlineData(Users.Customer, "/api/admin/promos")]
    [InlineData(Users.Customer, "/api/owner/vehicles")]
    [InlineData(Users.Customer, "/api/driver/trips")]
    [InlineData(Users.Owner, "/api/driver/trips")]
    [InlineData(Users.Admin, "/api/superadmin/users")]
    [InlineData(Users.Admin, "/api/superadmin/audit")]
    public async Task Role_pages_reject_the_wrong_role(string email, string url)
    {
        var res = await (await factory.As(email)).GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Theory]
    [InlineData("/api/bookings/mine")]
    [InlineData("/api/auth/me")]
    [InlineData("/api/notifications")]
    [InlineData("/api/owner/vehicles")]
    [InlineData("/api/superadmin/users")]
    public async Task Private_endpoints_need_a_login(string url)
    {
        var res = await factory.Anonymous().GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}
