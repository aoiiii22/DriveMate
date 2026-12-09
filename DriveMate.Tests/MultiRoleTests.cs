using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>One account with several roles: Leo (ownerdriver@) is both an Owner and a Driver.</summary>
public class MultiRoleTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private static List<string> Strings(JsonElement array) => array.EnumerateArray().Select(e => e.GetString()!).ToList();

    [Fact]
    public async Task Login_returns_the_main_role_and_every_role()
    {
        var res = await factory.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = Users.OwnerDriver, password = DriveMateFactory.DemoPassword });
        var user = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("user");

        Assert.Equal("Owner", user.GetProperty("role").GetString());
        Assert.Equal(["Customer", "Driver", "Owner"], Strings(user.GetProperty("roles")).Order());
    }

    [Fact]
    public async Task Owner_driver_can_use_both_dashboards()
    {
        var leo = await factory.As(Users.OwnerDriver);

        var cars = await leo.GetFromJsonAsync<JsonElement>("/api/owner/vehicles");
        Assert.Contains(cars.EnumerateArray(), c => c.GetProperty("plateNumber").GetString() == "NLR 7531");
        Assert.Equal(HttpStatusCode.OK, (await leo.GetAsync("/api/driver/me")).StatusCode);
    }

    [Fact]
    public async Task Super_admin_list_shows_every_role_and_the_driver_filter_finds_owner_drivers()
    {
        var superAdmin = await factory.As(Users.SuperAdmin);

        var drivers = await superAdmin.GetFromJsonAsync<JsonElement>("/api/superadmin/users?role=Driver");
        var leo = drivers.EnumerateArray().Single(u => u.GetProperty("email").GetString() == Users.OwnerDriver);
        Assert.Contains("Driver", Strings(leo.GetProperty("roles")));
        Assert.Contains("Owner", Strings(leo.GetProperty("roles")));

        var owners = await superAdmin.GetFromJsonAsync<JsonElement>("/api/superadmin/users?role=Owner");
        Assert.Contains(owners.EnumerateArray(), u => u.GetProperty("email").GetString() == Users.OwnerDriver);

        // "Customer" still means plain customers, even though every partner also has the Customer role.
        var customers = await superAdmin.GetFromJsonAsync<JsonElement>("/api/superadmin/users?role=Customer");
        Assert.DoesNotContain(customers.EnumerateArray(), u => u.GetProperty("email").GetString() == Users.OwnerDriver);
    }

    [Fact]
    public async Task Super_admin_can_make_someone_owner_and_driver_and_back()
    {
        // A brand-new customer, so the shared demo accounts are never changed.
        var email = $"test-{Guid.NewGuid():N}@example.com";
        (await factory.Anonymous().PostAsJsonAsync("/api/auth/register",
            new { fullName = "Test Partner", email, password = "Start-Pass1" })).EnsureSuccessStatusCode();

        var superAdmin = await factory.As(Users.SuperAdmin);
        var id = (await superAdmin.GetFromJsonAsync<JsonElement>($"/api/superadmin/users?search={email}"))
            .EnumerateArray().Single().GetProperty("id").GetString();
        async Task<JsonElement> Detail() => await superAdmin.GetFromJsonAsync<JsonElement>($"/api/superadmin/users/{id}");

        // Owner + Driver: all three roles, main role Owner, and a driver profile is created.
        (await superAdmin.PutAsJsonAsync($"/api/superadmin/users/{id}/role", new { role = "OwnerDriver" })).EnsureSuccessStatusCode();
        var both = await Detail();
        Assert.Equal("Owner", both.GetProperty("role").GetString());
        Assert.Equal(["Customer", "Driver", "Owner"], Strings(both.GetProperty("roles")).Order());
        Assert.Equal(JsonValueKind.Object, both.GetProperty("driver").ValueKind);

        // Back to just Owner: the Driver role goes away.
        (await superAdmin.PutAsJsonAsync($"/api/superadmin/users/{id}/role", new { role = "Owner" })).EnsureSuccessStatusCode();
        Assert.Equal(["Customer", "Owner"], Strings((await Detail()).GetProperty("roles")).Order());

        // Anything that isn't a known choice is refused.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await superAdmin.PutAsJsonAsync($"/api/superadmin/users/{id}/role", new { role = "SuperAdmin" })).StatusCode);
    }
}
