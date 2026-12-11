using System.Text.Json;
using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>One place from the shared list (frontend/src/data/places.json).</summary>
/// <param name="Km">Approximate one-way road distance from San Jose City; null = can't be reached by car (island provinces).</param>
/// <param name="Mountain">Steep mountain roads (Cordillera, Sierra Madre): the distance fee costs 20% more.</param>
public record Place(string Id, string Name, string Kind, string Province, string Region, string IslandGroup,
    int? Km = null, bool Mountain = false)
{
    /// <summary>Trips can go here: on mainland Luzon, reachable by road (not an island province).</summary>
    public bool ReachableByCar => IslandGroup == "Luzon" && Km is not null;

    /// <summary>"San Jose City, Nueva Ecija", or just "Cebu" for a province. Same rule as placeLabel() in places.ts.</summary>
    public string Label => Kind == "province" ? Name : $"{Name}, {Province}";
}

/// <summary>
/// The places customers can choose in the booking form. Loaded once from Data/places.json, the same file the
/// website uses, so there is only one list. Used to reject places that aren't in it (never trust the browser),
/// and later for things like distance pricing.
/// </summary>
public class PlaceCatalog
{
    private readonly Dictionary<string, Place> byId;

    public IReadOnlyList<Place> All { get; }

    /// <summary>"Meet the owner" only happens in this city (DriveMate's launch area: San Jose City).</summary>
    public string MeetingCityId { get; }

    /// <summary>"San Jose City, Nueva Ecija": where every car is kept and every hand-over happens.</summary>
    public string MeetingCityLabel => Find(MeetingCityId)?.Label ?? "San Jose City, Nueva Ecija";

    /// <summary>Suggested meeting spots in that city (customers can also type another one).</summary>
    public IReadOnlyList<string> MeetingPoints { get; }

    public PlaceCatalog(IReadOnlyList<Place> places, string meetingCityId = "nueva-ecija/san-jose-city", IReadOnlyList<string>? meetingPoints = null)
    {
        All = places;
        byId = places.ToDictionary(p => p.Id, StringComparer.Ordinal);
        MeetingCityId = meetingCityId;
        MeetingPoints = meetingPoints ?? [];
    }

    /// <summary>Reads Data/places.json next to the app (copied there by DriveMate.Server.csproj).</summary>
    public static PlaceCatalog Load(string? path = null)
    {
        path ??= Path.Combine(AppContext.BaseDirectory, "Data", "places.json");
        using var stream = File.OpenRead(path);
        var file = JsonSerializer.Deserialize<PlaceFile>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException($"{path} is empty.");
        return new PlaceCatalog(file.Places, file.MeetingCityId ?? "nueva-ecija/san-jose-city", file.MeetingPoints);
    }

    public Place? Find(string? id) => id is not null && byId.TryGetValue(id, out var place) ? place : null;

    /// <summary>
    /// The readable pick-up text saved on the booking (shown on payment, My trips and the dashboards).
    /// Meet the owner: "SM City San Jose, main entrance, San Jose City, Nueva Ecija"; Delivery: "street, city";
    /// Airport: the terminal. Same rule as describePickup() in places.ts.
    /// </summary>
    public static string DescribePickup(HandoverType handover, Place? place, string? detail)
    {
        var d = detail?.Trim() ?? "";
        if (handover == HandoverType.Airport) return d;
        return string.Join(", ", new[] { d, place?.Label ?? "" }.Where(s => s.Length > 0));
    }

    private record PlaceFile(List<Place> Places, string? MeetingCityId, List<string>? MeetingPoints);
}
