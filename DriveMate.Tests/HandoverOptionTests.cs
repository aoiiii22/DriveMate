using DriveMate.Server.Models;
using DriveMate.Server.Services;

namespace DriveMate.Tests;

/// <summary>
/// Checks the SOLID promises of the hand-over options (see SOLID.md):
/// every HandoverType has a class (Open/Closed), and every class keeps the same contract (Liskov).
/// </summary>
public class HandoverOptionTests
{
    private static readonly IHandoverOption[] All = [new OwnerLocationHandover(), new DeliveryHandover(), new AirportHandover()];

    [Fact]
    public void Every_handover_type_has_an_option()
    {
        var catalog = new HandoverCatalog(All);
        foreach (var type in Enum.GetValues<HandoverType>())
            Assert.Equal(type, catalog.Find(type)?.Type);
    }

    [Fact]
    public void Every_option_keeps_the_same_contract()
    {
        var noFees = new VehicleHandoverFees(null, null);
        foreach (var option in All)
        {
            // Never throws, always has messages, and says "not offered" with null instead of an error.
            Assert.False(string.IsNullOrWhiteSpace(option.MissingPlaceMessage));
            Assert.Contains("San Jose", option.OutsideCityMessage("San Jose City"));
            var fee = option.FeeFor(noFees);
            Assert.True(fee is null or >= 0m);
        }
    }

    [Theory]
    [InlineData(HandoverType.OwnerLocation, 0)]
    [InlineData(HandoverType.Delivery, 350)]
    public void Fees_follow_the_owner_settings(HandoverType type, decimal expected)
    {
        var option = new HandoverCatalog(All).Find(type)!;
        Assert.Equal(expected, option.FeeFor(new VehicleHandoverFees(350m, 900m)));
        Assert.Null(option.UnavailableReason("San Jose City"));
    }

    [Fact]
    public void Airport_pickup_is_turned_off()
    {
        var airport = new AirportHandover();
        Assert.NotNull(airport.UnavailableReason("San Jose City"));
        Assert.Null(airport.FeeFor(new VehicleHandoverFees(350m, 900m)));
    }
}
