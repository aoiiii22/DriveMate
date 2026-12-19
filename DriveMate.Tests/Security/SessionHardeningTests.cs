using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using DriveMate.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace DriveMate.Tests.Security;

/// <summary>
/// Fixes from the December 2026 pen test: tokens end when the password changes and can't be refreshed forever,
/// wrong passwords typed by a stranger don't log the real user out, and API responses carry browser safety headers.
/// </summary>
public class SessionHardeningTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private sealed record AuthBody(string Token);

    private HttpClient WithToken(string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<string> Login(string email, string password = DriveMateFactory.DemoPassword)
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password });
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<AuthBody>())!.Token;
    }

    [Fact]
    public async Task Changing_the_password_signs_out_every_other_device()
    {
        var phone = await Login(Users.OtherCustomer);
        var laptop = await Login(Users.OtherCustomer);

        var res = await WithToken(phone).PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = DriveMateFactory.DemoPassword, newPassword = "New-Pass-2026!" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var fresh = (await res.Content.ReadFromJsonAsync<AuthBody>())!.Token;

        // The device that changed it keeps working with the new token; every old token is refused, refresh included.
        Assert.Equal(HttpStatusCode.OK, (await WithToken(fresh).GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(laptop).GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(laptop).PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(phone).GetAsync("/api/auth/me")).StatusCode);

        // Put the demo password back for other tests in this class.
        (await WithToken(fresh).PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = "New-Pass-2026!", newPassword = DriveMateFactory.DemoPassword })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task A_login_can_be_refreshed_for_30_days_and_no_longer()
    {
        string recent, old;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var tokens = scope.ServiceProvider.GetRequiredService<ITokenService>();
            var user = (await users.FindByEmailAsync(Users.OtherOwner))!;
            var roles = await users.GetRolesAsync(user);
            recent = tokens.Create(user, roles, loginAt: DateTimeOffset.UtcNow.AddDays(-29)).Token;
            old = tokens.Create(user, roles, loginAt: DateTimeOffset.UtcNow.AddDays(-31)).Token;
        }

        var refreshed = await WithToken(recent).PostAsync("/api/auth/refresh", null);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        // The new token keeps the ORIGINAL login time, so refreshing can't stretch the 30 days.
        var newToken = new JwtSecurityTokenHandler().ReadJwtToken((await refreshed.Content.ReadFromJsonAsync<AuthBody>())!.Token);
        var loginAt = DateTimeOffset.FromUnixTimeSeconds(long.Parse(newToken.Claims.First(c => c.Type == TokenService.LoginAtClaim).Value));
        Assert.True(loginAt < DateTimeOffset.UtcNow.AddDays(-28));

        // A 31-day-old login still works until its 8 hours run out, but can't be renewed.
        Assert.Equal(HttpStatusCode.OK, (await WithToken(old).GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(old).PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task Wrong_passwords_from_a_stranger_do_not_log_the_owner_out_but_a_ban_does()
    {
        var owner = await Login(Users.OtherDriver);
        var stranger = factory.CreateClient();
        HttpStatusCode last = 0;
        for (var i = 0; i < 5; i++)
            last = (await stranger.PostAsJsonAsync("/api/auth/login", new { email = Users.OtherDriver, password = "wrong-password" })).StatusCode;
        Assert.Equal(HttpStatusCode.TooManyRequests, last); // new logins are still blocked for 15 minutes...

        Assert.Equal(HttpStatusCode.OK, (await WithToken(owner).GetAsync("/api/auth/me")).StatusCode); // ...but the open session stays

        var superAdmin = await factory.As(Users.SuperAdmin);
        string id;
        using (var scope = factory.Services.CreateScope())
            id = (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync(Users.OtherDriver))!.Id;
        Assert.Equal(HttpStatusCode.NoContent,
            (await superAdmin.PostAsJsonAsync($"/api/superadmin/users/{id}/lock", new { reason = "Pen test: ban check" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WithToken(owner).GetAsync("/api/auth/me")).StatusCode);

        (await superAdmin.PostAsync($"/api/superadmin/users/{id}/unlock", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Api_responses_carry_browser_safety_headers()
    {
        var res = await factory.Anonymous().GetAsync("/api/drivers/directory");
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("default-src 'none'", res.Headers.GetValues("Content-Security-Policy").Single());
    }
}

/// <summary>Without a proxy in front, a made-up X-Forwarded-For must not give a fresh login limit.</summary>
public class ForwardedHeaderTests(LowRateLimitFactory factory) : IClassFixture<LowRateLimitFactory>
{
    [Fact]
    public async Task A_fake_forwarded_address_does_not_reset_the_login_limit()
    {
        var client = factory.Anonymous();
        for (var i = 0; i < 3; i++)
            await client.PostAsJsonAsync("/api/auth/login", new { email = "nobody@example.com", password = "x" });

        for (var i = 0; i < 3; i++)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
            {
                Content = JsonContent.Create(new { email = "nobody@example.com", password = "x" }),
            };
            req.Headers.Add("X-Forwarded-For", $"203.0.113.{i + 10}");
            Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(req)).StatusCode);
        }
    }
}
