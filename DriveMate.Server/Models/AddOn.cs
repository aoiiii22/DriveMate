using System.ComponentModel.DataAnnotations;

namespace DriveMate.Server.Models;

/// <summary>Paid extras from DriveMate's fixed list. New kinds go at the end (stored as text, but keep the order anyway).</summary>
public enum AddOnKind { ChildSeat, PhoneHolder, CoolerBox, CampingGear, FullTank }

/// <summary>One kind of extra: its name and whether it is charged per rental day or once per trip.</summary>
public record AddOnInfo(AddOnKind Kind, string Name, bool PerDay, string Hint);

/// <summary>DriveMate's fixed list of extras. Owners tick the ones their car has and set their own price.</summary>
public static class AddOnCatalog
{
    public static readonly IReadOnlyList<AddOnInfo> All =
    [
        new(AddOnKind.ChildSeat, "Child car seat", true, "For kids up to about 4 years old"),
        new(AddOnKind.PhoneHolder, "Phone holder & charger", false, "Dashboard mount with a USB charger"),
        new(AddOnKind.CoolerBox, "Cooler box", false, "Keeps drinks and food cold on long drives"),
        new(AddOnKind.CampingGear, "Camping set", true, "Tent, mats and folding chairs"),
        new(AddOnKind.FullTank, "Full tank of fuel", false, "Get the car full; return it at any level"),
    ];

    public static AddOnInfo Info(AddOnKind kind) => All.First(a => a.Kind == kind);

    /// <summary>What one extra costs for this many rental days.</summary>
    public static decimal Cost(AddOnKind kind, decimal price, int days) => Info(kind).PerDay ? price * days : price;
}

/// <summary>An extra this car offers, at the owner's price (per day or per trip, see AddOnCatalog).</summary>
public class VehicleAddOn
{
    public int VehicleId { get; set; }
    public Vehicle? Vehicle { get; set; }
    public AddOnKind Kind { get; set; }

    [Range(1, 50_000)]
    public decimal Price { get; set; }
}

/// <summary>An extra the customer chose for a trip, with the price at the time (later price changes don't touch it).</summary>
public class BookingAddOn
{
    public int Id { get; set; }
    public int BookingId { get; set; }
    public Booking? Booking { get; set; }
    public AddOnKind Kind { get; set; }
    public decimal Price { get; set; }
    /// <summary>Price × days for per-day extras, or the price for per-trip ones.</summary>
    public decimal Total { get; set; }
}
