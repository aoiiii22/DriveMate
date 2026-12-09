using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace DriveMate.Tests.Infrastructure;

/// <summary>
/// Starts the real DriveMate API in memory (no network, no browser) with its own throw-away
/// SQLite file and uploads folder, filled with the normal demo data. Tests then call it over HTTP.
/// </summary>
public class DriveMateFactory : WebApplicationFactory<Program>
{
    public const string DemoPassword = "DriveMate123!";

    /// <summary>Login/register tries per minute. High for normal tests; RateLimitTests uses a low one.</summary>
    protected virtual int AuthPerMinute => 10_000;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "drivemate-tests", Guid.NewGuid().ToString("N"));
    private readonly ConcurrentDictionary<string, string> _tokens = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development"); // demo accounts are seeded in Development
        // UseSetting is applied before Program.cs reads these values, unlike ConfigureAppConfiguration.
        builder.UseSetting("Database:FilePath", Path.Combine(_folder, "test.db"));
        builder.UseSetting("Uploads:FolderPath", Path.Combine(_folder, "uploads"));
        // Every test request comes from the same "address", so lift the login rate limit (RateLimitTests checks it).
        builder.UseSetting("RateLimits:AuthPerMinute", AuthPerMinute.ToString());
    }

    /// <summary>A client with no login token: an anonymous visitor.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>A client logged in as a demo account. Tokens are reused so tests don't hit the login rate limit.</summary>
    public async Task<HttpClient> As(string email)
    {
        if (!_tokens.TryGetValue(email, out var token))
        {
            var res = await CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = DemoPassword });
            res.EnsureSuccessStatusCode();
            token = (await res.Content.ReadFromJsonAsync<TokenBody>())!.Token;
            _tokens[email] = token;
        }
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools(); // release the database file so it can be deleted
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private sealed record TokenBody(string Token);
}

/// <summary>Demo accounts from SeedData.</summary>
public static class Users
{
    public const string Customer = "customer@drivemate.local";   // Jhodel Sumaway, has 6 bookings
    public const string OtherCustomer = "customer2@drivemate.local"; // Shuntie Henry, no bookings
    public const string Owner = "owner@drivemate.local";         // Jazer Sanil, owns Vios, City, Fortuner, Xpander, Hiace
    public const string OtherOwner = "owner2@drivemate.local";   // Jaz Mejia
    public const string Driver = "driver@drivemate.local";       // Cloude Julian
    public const string OtherDriver = "driver2@drivemate.local"; // Lenard Lopez
    public const string Admin = "admin@drivemate.local";
    public const string SuperAdmin = "superadmin@drivemate.local";
    public const string OwnerDriver = "ownerdriver@drivemate.local"; // Kenjin Cordero, both Owner and Driver, owns one Vios
}

/// <summary>Tiny valid images for upload tests.</summary>
public static class TestImages
{
    /// <summary>A 1×1 PNG.</summary>
    public static byte[] Png => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public static MultipartFormDataContent Form(byte[] bytes, string fileName = "photo.png", int? bookingId = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", fileName);
        if (bookingId is { } id) form.Add(new StringContent(id.ToString()), "bookingId");
        return form;
    }
}
