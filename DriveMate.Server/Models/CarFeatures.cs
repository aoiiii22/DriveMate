namespace DriveMate.Server.Models;

/// <summary>Groups for the car page, and strict parsing of feature names sent by owners.</summary>
public static class CarFeatures
{
    public static readonly IReadOnlyDictionary<CarFeature, string> Groups = new Dictionary<CarFeature, string>
    {
        [CarFeature.AirConditioning] = "Comfort", [CarFeature.LeatherSeats] = "Comfort",
        [CarFeature.Sunroof] = "Comfort", [CarFeature.ThirdRowSeats] = "Comfort",
        [CarFeature.Bluetooth] = "Tech", [CarFeature.CarPlayAndroidAuto] = "Tech", [CarFeature.UsbCharging] = "Tech",
        [CarFeature.Dashcam] = "Tech", [CarFeature.Gps] = "Tech",
        [CarFeature.Airbags] = "Safety", [CarFeature.Abs] = "Safety", [CarFeature.ReverseCamera] = "Safety",
        [CarFeature.ParkingSensors] = "Safety", [CarFeature.ChildSeat] = "Safety",
        [CarFeature.RoofRack] = "Practical", [CarFeature.LargeTrunk] = "Practical",
        [CarFeature.PetFriendly] = "Practical", [CarFeature.TollTag] = "Practical",
    };

    /// <summary>
    /// Turns names like "Bluetooth" into features. Returns the names that aren't on the list.
    /// Numbers ("4") are rejected too: Enum.TryParse would accept them, but they aren't feature names.
    /// </summary>
    public static (HashSet<CarFeature> Features, List<string> Unknown) Parse(IEnumerable<string> names)
    {
        var features = new HashSet<CarFeature>();
        var unknown = new List<string>();
        foreach (var name in names)
        {
            if (!string.IsNullOrWhiteSpace(name) && !name.Trim().Any(char.IsDigit)
                && Enum.TryParse<CarFeature>(name.Trim(), ignoreCase: true, out var f) && Enum.IsDefined(f))
                features.Add(f);
            else
                unknown.Add(name);
        }
        return (features, unknown);
    }
}
