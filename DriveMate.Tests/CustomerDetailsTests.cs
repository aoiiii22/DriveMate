using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>
/// "Your details": customers fill in their personal details (photo, phone, 18+, address, emergency contact and
/// the "About you" questions) before booking. Admins see only totals compared with the deck.
/// </summary>
public class CustomerDetailsTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private static readonly Dictionary<string, string[]> DeckAnswers = new()
    {
        ["occupation"] = ["Private company employee"], ["hearAbout"] = ["Facebook"], ["gender"] = ["Male"],
        ["tripReasons"] = ["Family trip"], ["rentFrequency"] = ["First time"], ["drivingOption"] = ["Self-drive"],
        ["carTypes"] = ["Sedan"], ["groupSize"] = ["Just me"], ["drivingExperience"] = ["1–3 years"], ["payment"] = ["GCash"],
    };

    private static object Details(string birthDate, Dictionary<string, string[]>? answers = null) => new
    {
        birthDate, address = "12 Rizal Street, Brgy. Malasin", city = "San Jose City, Nueva Ecija",
        emergencyName = "Ana Santos (sister)", emergencyPhone = "+63 917 555 0199", answers = answers ?? DeckAnswers,
    };

    private static string YearsAgo(int years, int extraDays = 0) =>
        DateTime.Today.AddYears(-years).AddDays(extraDays).ToString("yyyy-MM-dd");

    private static object SelfDrive => new
    {
        vehicleId = 1, withDriver = false,
        start = DateTime.Today.AddDays(200).AddHours(8), end = DateTime.Today.AddDays(201).AddHours(18),
        acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
        pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
    };

    /// <summary>A brand-new customer, so tests never change the shared demo accounts.</summary>
    private async Task<HttpClient> NewCustomer()
    {
        var res = await factory.Anonymous().PostAsJsonAsync("/api/auth/register",
            new { fullName = "Test Renter", email = $"test-{Guid.NewGuid():N}@example.com", password = DriveMateFactory.DemoPassword });
        res.EnsureSuccessStatusCode();
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<string?> Title(HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();

    [Fact]
    public async Task New_customers_must_fill_in_their_details_before_booking()
    {
        var client = await NewCustomer();

        var details = await client.GetFromJsonAsync<JsonElement>("/api/me/details");
        Assert.False(details.GetProperty("isComplete").GetBoolean());
        var missing = details.GetProperty("missing").EnumerateArray().Select(m => m.GetString()).ToList();
        Assert.Contains("Profile photo", missing);
        Assert.Contains("Emergency contact", missing);
        Assert.Equal(10, details.GetProperty("questions").GetArrayLength());

        var blocked = await client.PostAsJsonAsync("/api/bookings", SelfDrive);
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("Please complete your personal details before booking.", await Title(blocked));

        // Photo and phone (account), then the rest.
        var upload = await client.PostAsync("/api/files", TestImages.Form(TestImages.Png));
        var photoId = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await client.PutAsJsonAsync("/api/auth/me", new { fullName = "Test Renter", phoneNumber = "+63 917 555 0100", photoId })).EnsureSuccessStatusCode();
        var saved = await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(25)));
        saved.EnsureSuccessStatusCode();
        Assert.True((await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isComplete").GetBoolean());

        // Details done: the booking now gets past that check (and stops at the licence check instead).
        var next = await client.PostAsJsonAsync("/api/bookings", SelfDrive);
        Assert.Equal(HttpStatusCode.Forbidden, next.StatusCode);
        Assert.StartsWith("Self-drive needs a verified driver's licence", await Title(next));
    }

    [Fact]
    public async Task Booking_needs_the_terms_and_privacy_policy_ticked()
    {
        var mark = await factory.As(Users.Customer);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, withDriver = false,
            start = DateTime.Today.AddDays(220).AddHours(8), end = DateTime.Today.AddDays(221).AddHours(18),
            acceptAgreement = true, acceptTerms = false, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Terms and Conditions and the Privacy Policy", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Details_are_checked_on_the_server()
    {
        var client = await NewCustomer();

        // Under 18 (turns 18 tomorrow).
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(18, 1)))).StatusCode);
        // Exactly 18 today is fine.
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(18)))).StatusCode);

        Dictionary<string, string[]> With(string key, params string[] values) => new(DeckAnswers) { [key] = values };
        // An answer that isn't in the list, two answers to a one-answer question, an unknown question, a missing answer.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(30), With("payment", "Bitcoin")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(30), With("gender", "Male", "Female")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(30), With("salary", "High")))).StatusCode);
        var partial = new Dictionary<string, string[]>(DeckAnswers);
        partial.Remove("groupSize");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(30), partial))).StatusCode);

        // Several car types are allowed.
        var ok = await client.PutAsJsonAsync("/api/me/details", Details(YearsAgo(30), With("carTypes", "Van", "Sedan")));
        ok.EnsureSuccessStatusCode();
        var carTypes = (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("answers").GetProperty("carTypes");
        Assert.Equal(["Sedan", "Van"], carTypes.EnumerateArray().Select(i => i.GetString()!).ToArray()); // the list's order
    }

    [Fact]
    public async Task Owners_see_the_renters_photo_age_and_city_but_not_the_address()
    {
        var owner = await factory.As(Users.Owner);
        var bookings = await owner.GetFromJsonAsync<JsonElement>("/api/owner/bookings");
        var mark = bookings.EnumerateArray().First(b => b.GetProperty("customerName").GetString() == "Jhodel Sumaway");

        Assert.Equal("/images/avatars/mark.svg", mark.GetProperty("customerPhotoUrl").GetString());
        Assert.Equal("San Jose City, Nueva Ecija", mark.GetProperty("customerCity").GetString());
        var birth = new DateTime(1998, 3, 14); // the venture deck persona: Mark, 28
        var age = DateTime.Today.Year - birth.Year - (DateTime.Today < birth.AddYears(DateTime.Today.Year - birth.Year) ? 1 : 0);
        Assert.Equal(age, mark.GetProperty("customerAge").GetInt32());
        Assert.DoesNotContain("Maharlika", mark.GetRawText()); // the street address stays private
    }

    [Fact]
    public async Task Admins_see_one_bookings_renter_details_and_each_look_is_logged()
    {
        var bookingId = (await (await factory.As(Users.Customer)).GetFromJsonAsync<JsonElement>("/api/bookings/mine"))
            .EnumerateArray().First().GetProperty("id").GetInt32();
        var admin = await factory.As(Users.Admin);

        // Opened twice (e.g. clicked again) but logged once.
        for (var i = 0; i < 2; i++)
        {
            var r = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/bookings/{bookingId}/renter");
            Assert.Equal("Jhodel Sumaway", r.GetProperty("fullName").GetString());
            Assert.StartsWith("123 Maharlika Highway", r.GetProperty("address").GetString());
            Assert.Equal("Liza Sumaway (mother)", r.GetProperty("emergencyName").GetString());
            Assert.True(r.GetProperty("isComplete").GetBoolean());
            Assert.False(r.TryGetProperty("answers", out _)); // the "About you" answers stay private
        }
        var audit = (await (await factory.As(Users.SuperAdmin)).GetFromJsonAsync<JsonElement>("/api/superadmin/audit?action=RenterDetailsViewed"))
            .EnumerateArray().Where(a => a.GetProperty("details").GetString()!.StartsWith($"Booking #{bookingId} ")).ToList();
        Assert.Single(audit);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/admin/bookings/999999/renter")).StatusCode);
        foreach (var who in new[] { Users.Customer, Users.Owner })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As(who)).GetAsync($"/api/admin/bookings/{bookingId}/renter")).StatusCode);
    }

    [Fact]
    public async Task Admins_list_customers_and_open_one_customers_personal_information()
    {
        var admin = await factory.As(Users.Admin);
        var list = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/customers")).EnumerateArray().ToList();
        var mark = list.First(c => c.GetProperty("fullName").GetString() == "Jhodel Sumaway");
        Assert.True(mark.GetProperty("detailsComplete").GetBoolean());
        Assert.True(mark.GetProperty("bookings").GetInt32() >= 6);
        Assert.Equal("San Jose City, Nueva Ecija", mark.GetProperty("city").GetString());
        // Customers only, and the list has no emails, addresses or survey answers.
        Assert.DoesNotContain(list, c => c.GetProperty("fullName").GetString() == "Jazer Sanil"); // an owner
        var raw = await admin.GetStringAsync("/api/admin/customers");
        Assert.DoesNotContain("@", raw);
        Assert.DoesNotContain("Maharlika", raw);

        var search = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/customers?search=shuntie")).EnumerateArray().ToList();
        Assert.Contains(search, c => c.GetProperty("fullName").GetString()!.StartsWith("Shuntie"));
        Assert.DoesNotContain(search, c => c.GetProperty("fullName").GetString() == "Jhodel Sumaway");

        // Clicking the name: personal information only, logged once even if opened twice.
        var id = mark.GetProperty("userId").GetString();
        for (var i = 0; i < 2; i++)
        {
            var d = await admin.GetFromJsonAsync<JsonElement>($"/api/admin/customers/{id}");
            Assert.StartsWith("123 Maharlika Highway", d.GetProperty("address").GetString());
            Assert.Equal("+63 917 555 0101", d.GetProperty("emergencyPhone").GetString());
            Assert.False(d.TryGetProperty("answers", out _));
            Assert.DoesNotContain("Private company employee", d.GetRawText());
            // Their IDs: the demo customer is already verified.
            var ids = d.GetProperty("ids");
            Assert.Equal("Approved", ids.GetProperty("status").GetString());
            Assert.False(string.IsNullOrEmpty(ids.GetProperty("licenseNumber").GetString()));
        }
        var audit = (await (await factory.As(Users.SuperAdmin)).GetFromJsonAsync<JsonElement>("/api/superadmin/audit?action=CustomerDetailsViewed"))
            .EnumerateArray().Where(a => a.GetProperty("targetName").GetString() == "Jhodel Sumaway").ToList();
        Assert.Single(audit);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/admin/customers/not-a-user")).StatusCode);
        foreach (var who in new[] { Users.Customer, Users.Owner })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As(who)).GetAsync("/api/admin/customers")).StatusCode);
    }

    [Fact]
    public async Task Admins_list_every_booking_with_search_and_status_filter()
    {
        var admin = await factory.As(Users.Admin);
        var all = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/bookings")).EnumerateArray().ToList();
        Assert.True(all.Count >= 6); // Jhodel's demo bookings, at least
        Assert.DoesNotContain("@", (await admin.GetStringAsync("/api/admin/bookings"))); // names only, no emails

        var marks = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/bookings?search=sumaway")).EnumerateArray().ToList();
        Assert.NotEmpty(marks);
        Assert.All(marks, b => Assert.Equal("Jhodel Sumaway", b.GetProperty("customerName").GetString()));

        var id = all[0].GetProperty("id").GetInt32();
        var byId = (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/bookings?search=%23{id}")).EnumerateArray().ToList();
        Assert.Equal(id, Assert.Single(byId).GetProperty("id").GetInt32());

        var done = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/bookings?status=Completed")).EnumerateArray().ToList();
        Assert.All(done, b => Assert.Equal("Completed", b.GetProperty("status").GetString()));

        // Profit per booking: the customer's total = owner's share + driver's share + DriveMate's profit.
        Assert.All(done, b => Assert.Equal(b.GetProperty("totalPrice").GetDecimal(),
            b.GetProperty("ownerPayout").GetDecimal() + b.GetProperty("driverPayout").GetDecimal() + b.GetProperty("profit").GetDecimal()));
        Assert.Contains(done, b => b.GetProperty("profit").GetDecimal() > 0);
        var cancelled = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/bookings?status=Cancelled")).EnumerateArray().ToList();
        Assert.All(cancelled, b => Assert.Equal(0m, b.GetProperty("profit").GetDecimal())); // refunded, so no profit

        foreach (var who in new[] { Users.Customer, Users.Owner })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As(who)).GetAsync("/api/admin/bookings")).StatusCode);
    }

    [Fact]
    public async Task Admins_compare_real_customers_with_the_deck()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As(Users.Customer)).GetAsync("/api/admin/customer-profile")).StatusCode);

        var stats = await (await factory.As(Users.Admin)).GetFromJsonAsync<JsonElement>("/api/admin/customer-profile");
        // Demo data: Mark matches the deck on everything; Bea doesn't.
        Assert.True(stats.GetProperty("responses").GetInt32() >= 2);
        Assert.True(stats.GetProperty("fullMatches").GetInt32() >= 1);

        var questions = stats.GetProperty("questions").EnumerateArray().ToList();
        var hearAbout = questions.First(q => q.GetProperty("key").GetString() == "hearAbout");
        Assert.Equal(["Facebook"], hearAbout.GetProperty("target").EnumerateArray().Select(t => t.GetString()!).ToArray());
        // The rental questions have no deck answer.
        var payment = questions.First(q => q.GetProperty("key").GetString() == "payment");
        Assert.Equal(0, payment.GetProperty("target").GetArrayLength());
        // Age groups come from birthdates (Mark and Bea are both adults).
        Assert.True(stats.GetProperty("ageGroups").EnumerateArray().Sum(g => g.GetProperty("count").GetInt32()) >= 2);
        // Totals only: no names, emails or addresses.
        Assert.DoesNotContain("Sumaway", stats.GetRawText());
        Assert.DoesNotContain("@", stats.GetRawText());
    }
}
