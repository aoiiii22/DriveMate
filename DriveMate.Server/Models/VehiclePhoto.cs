using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>
/// One photo in a car's gallery (up to MaxPerVehicle). The photo with the lowest Position is the cover,
/// which is also copied to Vehicle.ImageUrl/PhotoId so search cards, bookings and the admin pages keep working.
/// </summary>
public class VehiclePhoto
{
    public const int MaxPerVehicle = 10;

    public int Id { get; set; }

    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }

    /// <summary>An owner's upload (public once attached). Null for the built-in demo photos.</summary>
    public Guid? FileId { get; set; }
    public StoredFile? File { get; set; }

    /// <summary>What the browser loads: "/api/files/{id}" for uploads, "/images/cars/x.jpg" for demo photos.</summary>
    [MaxLength(300)]
    public string Url { get; set; } = string.Empty;

    /// <summary>0 = cover, then 1, 2, 3... in the order the owner chose.</summary>
    public int Position { get; set; }

    /// <summary>Optional short description ("Dashboard"), used in the image's alt text.</summary>
    [MaxLength(100)]
    public string? Caption { get; set; }
}

/// <summary>One ticked feature of a car (a row per car + feature, so search can filter on it in SQL).</summary>
public class VehicleFeature
{
    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public CarFeature Feature { get; set; }
}
