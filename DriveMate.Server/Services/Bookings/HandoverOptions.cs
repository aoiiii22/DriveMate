using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>The hand-over prices a car's owner set. Null = the owner doesn't offer that option.</summary>
public record VehicleHandoverFees(decimal? DeliveryFee, decimal? AirportFee);

/// <summary>
/// One way of getting the car to the customer.
///
/// SOLID: O = Open/Closed. The booking code works with ANY hand-over option through this contract, so adding a
/// new option (e.g. "hotel drop-off") means writing one new class, without editing BookingService
/// (before, every new option meant editing switch statements in the controller).
/// SOLID: L = Liskov Substitution. Every option keeps the same promises: it never throws, it returns null
/// (not an exception) when a car doesn't offer it, and it always has a message for a missing or wrong place.
/// So any option can be used wherever an IHandoverOption is expected.
/// </summary>
public interface IHandoverOption
{
    HandoverType Type { get; }

    /// <summary>Why DriveMate doesn't offer this option at all, or null when it is offered.</summary>
    string? UnavailableReason(string meetingCityLabel);

    /// <summary>The fee for this car, or null when this car doesn't offer the option.</summary>
    decimal? FeeFor(VehicleHandoverFees fees);

    /// <summary>Shown when the customer didn't pick a place from the list.</summary>
    string MissingPlaceMessage { get; }

    /// <summary>Shown when the place is outside the city DriveMate operates in.</summary>
    string OutsideCityMessage(string meetingCityLabel);
}

/// <summary>Meet the owner at a meeting point. Free.</summary>
public class OwnerLocationHandover : IHandoverOption
{
    public HandoverType Type => HandoverType.OwnerLocation;
    public string? UnavailableReason(string meetingCityLabel) => null;
    public decimal? FeeFor(VehicleHandoverFees fees) => 0m;
    public string MissingPlaceMessage => "Choose a meeting point from the list.";
    public string OutsideCityMessage(string meetingCityLabel) => $"Meeting points are in {meetingCityLabel} only.";
}

/// <summary>The owner delivers the car, for the delivery fee they set (if they offer delivery).</summary>
public class DeliveryHandover : IHandoverOption
{
    public HandoverType Type => HandoverType.Delivery;
    public string? UnavailableReason(string meetingCityLabel) => null;
    public decimal? FeeFor(VehicleHandoverFees fees) => fees.DeliveryFee;
    public string MissingPlaceMessage => "Choose the delivery city or town from the list.";
    public string OutsideCityMessage(string meetingCityLabel) => $"Delivery is in {meetingCityLabel} only. Enter an address there.";
}

/// <summary>
/// NAIA airport pick-up is turned off (DriveMate only operates in San Jose City). The option and the AirportFee
/// column are kept so it can be switched back on by changing this one class.
/// </summary>
public class AirportHandover : IHandoverOption
{
    public HandoverType Type => HandoverType.Airport;
    public string? UnavailableReason(string meetingCityLabel) =>
        $"Airport pick-up isn't offered. Meet the owner or get the car delivered in {meetingCityLabel}.";
    public decimal? FeeFor(VehicleHandoverFees fees) => null;
    public string MissingPlaceMessage => "Choose a meeting point from the list.";
    public string OutsideCityMessage(string meetingCityLabel) => $"Meeting points are in {meetingCityLabel} only.";
}

/// <summary>Finds the registered option for a hand-over type (all options come from Program.cs).</summary>
public class HandoverCatalog(IEnumerable<IHandoverOption> options)
{
    private readonly Dictionary<HandoverType, IHandoverOption> byType = options.ToDictionary(o => o.Type);

    /// <summary>The option for this type, or null if no class handles it.</summary>
    public IHandoverOption? Find(HandoverType type) => byType.GetValueOrDefault(type);
}
