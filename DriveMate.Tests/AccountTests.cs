using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>Profile editing and change password (PUT /api/auth/me, POST /api/auth/change-password).</summary>
public class AccountTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private const string Password = "Start-Pass1";

    /// <summary>Signs up a brand-new customer, so tests never change the shared demo accounts.</summary>
    private async Task<(HttpClient Client, string Email)> NewUser()
    {
        var email = $"test-{Guid.NewGuid():N}@example.com";
        var res = await factory.Anonymous().PostAsJsonAsync("/api/auth/register",
            new { fullName = "Test Person", email, password = Password });
        res.EnsureSuccessStatusCode();
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, email);
    }

    private async Task<Guid> Upload(HttpClient client)
    {
        var res = await client.PostAsync("/api/files", TestImages.Form(TestImages.Png));
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Update_profile_changes_name_phone_and_photo_and_returns_a_fresh_token()
    {
        var (client, _) = await NewUser();
        var photo = await Upload(client);

        var res = await client.PutAsJsonAsync("/api/auth/me", new { fullName = "  Ana Reyes ", phoneNumber = "+63 917 555 0101", photoId = photo });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(string.IsNullOrEmpty(body.GetProperty("token").GetString()));
        var user = body.GetProperty("user");
        Assert.Equal("Ana Reyes", user.GetProperty("fullName").GetString());
        Assert.Equal("+63 917 555 0101", user.GetProperty("phoneNumber").GetString());
        Assert.Equal($"/api/files/{photo}", user.GetProperty("profilePhotoUrl").GetString());

        // A profile photo is shown to other people, so it becomes viewable without a login.
        Assert.Equal(HttpStatusCode.OK, (await factory.Anonymous().GetAsync($"/api/files/{photo}")).StatusCode);

        // Removing the photo.
        var cleared = await client.PutAsJsonAsync("/api/auth/me", new { fullName = "Ana Reyes" });
        var clearedUser = (await cleared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("user");
        Assert.Equal(JsonValueKind.Null, clearedUser.GetProperty("profilePhotoUrl").ValueKind);
        Assert.Equal(JsonValueKind.Null, clearedUser.GetProperty("phoneNumber").ValueKind);
    }

    [Fact]
    public async Task Update_profile_validates_input()
    {
        var (client, _) = await NewUser();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/auth/me", new { fullName = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsJsonAsync("/api/auth/me", new { fullName = new string('a', 101) })).StatusCode);
    }

    [Fact]
    public async Task Cannot_use_someone_elses_upload_as_profile_photo()
    {
        var (owner, _) = await NewUser();
        var (other, _) = await NewUser();
        var photo = await Upload(owner);

        var res = await other.PutAsJsonAsync("/api/auth/me", new { fullName = "Thief", photoId = photo });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.Anonymous().GetAsync($"/api/files/{photo}")).StatusCode);
    }

    [Fact]
    public async Task Change_password_needs_the_current_password()
    {
        var (client, _) = await NewUser();
        var res = await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "Wrong-Pass1", newPassword = "New-Pass-22" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("current password is not correct", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Change_password_rejects_a_weak_new_password()
    {
        var (client, _) = await NewUser();
        var res = await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = Password, newPassword = "alllowercase" });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Change_password_works_and_the_old_password_stops_working()
    {
        var (client, email) = await NewUser();
        var res = await client.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = Password, newPassword = "New-Pass-22" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode); // with a fresh token; other devices are signed out (SessionHardeningTests)

        var anon = factory.Anonymous();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anon.PostAsJsonAsync("/api/auth/login", new { email, password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await anon.PostAsJsonAsync("/api/auth/login", new { email, password = "New-Pass-22" })).StatusCode);
    }

    [Fact]
    public async Task View_as_session_cannot_change_the_users_profile_or_password()
    {
        var superAdmin = await factory.As(Users.SuperAdmin);
        var users = await superAdmin.GetFromJsonAsync<JsonElement>("/api/superadmin/users?search=customer2");
        var target = users.EnumerateArray().First().GetProperty("id").GetString();
        var session = await (await superAdmin.PostAsync($"/api/superadmin/users/{target}/view-as", null)).Content.ReadFromJsonAsync<JsonElement>();

        var viewAs = factory.CreateClient();
        viewAs.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await viewAs.PutAsJsonAsync("/api/auth/me", new { fullName = "Changed" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await viewAs.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "x", newPassword = "New-Pass-22" })).StatusCode);
    }
}
