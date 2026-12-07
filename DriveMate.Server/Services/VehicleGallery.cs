using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>Keeps a car's gallery tidy: positions 0, 1, 2... and the cover copied onto the Vehicle row.</summary>
public static class VehicleGallery
{
    /// <summary>The drawing shown when a car has no photos yet.</summary>
    public static string Placeholder(VehicleType type) => $"/images/vehicles/{type.ToString().ToLowerInvariant()}.svg";

    /// <summary>
    /// Renumbers the photos (keeping their order) and copies the first one to Vehicle.ImageUrl/PhotoId.
    /// Call after any change to v.Photos (which must be loaded, e.g. with Include).
    /// </summary>
    public static void SyncCover(Vehicle v)
    {
        var ordered = v.Photos.OrderBy(p => p.Position).ThenBy(p => p.Id).ToList();
        for (var i = 0; i < ordered.Count; i++) ordered[i].Position = i;

        var cover = ordered.FirstOrDefault();
        v.ImageUrl = cover?.Url ?? Placeholder(v.Type);
        v.PhotoId = cover?.FileId;
    }
}
