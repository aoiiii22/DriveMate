using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>The booking form's driver dropdown: every driver, labelled Free / On a trip / Off for the chosen dates.</summary>
public class DriverListTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private static string Range(int startOffset, int endOffset)
    {
        var start = DateTime.Today.AddDays(startOffset).AddHours(8);
        var end = DateTime.Today.AddDays(endOffset).AddHours(18);
        return $"start={start:yyyy-MM-ddTHH:mm:ss}&end={end:yyyy-MM-ddTHH:mm:ss}";
    }

    private async Task<Dictionary<string, JsonElement>> List(int startOffset, int endOffset)
    {
        var list = await factory.Anonymous().GetFromJsonAsync<List<JsonElement>>($"/api/drivers?{Range(startOffset, endOffset)}");
        return list!.ToDictionary(d => d.GetProperty("fullName").GetString()!);
    }

    [Fact]
    public async Task Lists_every_driver_with_their_status_for_the_dates()
    {
        // Seed: Jose drives the confirmed Fortuner trip in 3-5 days; Paolo has nothing then.
        var later = await List(3, 5);
        Assert.Equal("OnTrip", later["Lenard Lopez"].GetProperty("status").GetString());
        Assert.Equal(DateTime.Today.AddDays(5).AddHours(8), later["Lenard Lopez"].GetProperty("busyUntil").GetDateTime());
        Assert.Equal("Free", later["Cloude Julian"].GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, later["Cloude Julian"].GetProperty("busyUntil").ValueKind);

        // Free drivers come first, so the form can pick the first one by default.
        var first = (await factory.Anonymous().GetFromJsonAsync<List<JsonElement>>($"/api/drivers?{Range(3, 5)}"))!.First();
        Assert.Equal("Free", first.GetProperty("status").GetString());

        // Far in the future nobody is busy.
        Assert.All((await List(60, 62)).Values, d => Assert.Equal("Free", d.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task Needs_valid_dates()
    {
        var anon = factory.Anonymous();
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.GetAsync("/api/drivers")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.GetAsync($"/api/drivers?{Range(5, 3)}")).StatusCode);
    }
}
