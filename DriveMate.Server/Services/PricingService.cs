using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>The result of a price calculation, broken down for the trip summary.</summary>
public record PriceQuote(
    int Days, decimal VehicleCost, decimal LongRentalDiscount, decimal DriverCost, decimal ProtectionCost,
    decimal DeliveryFee, ProtectionPlan Plan, decimal SecurityDeposit)
{
    /// <summary>Set with `quote with { PromoDiscount = ... }` after checking a promo code.</summary>
    public decimal PromoDiscount { get; init; }

    /// <summary>Driver trips leaving Nueva Ecija: a daily fee for the driver's meals and lodging (see PricingService).</summary>
    public decimal OutOfTownFee { get; init; }

    /// <summary>Holiday pricing: the extra for rental days on peak dates. Already included in VehicleCost.</summary>
    public decimal HolidaySurcharge { get; init; }

    /// <summary>How many rental days fall on peak dates, and the car's surcharge (percent) at the time.</summary>
    public int PeakDays { get; init; }
    public int HolidayPercent { get; init; }

    /// <summary>Weekend pricing: the extra for Friday–Sunday rental days (not already holiday days). Included in VehicleCost.</summary>
    public decimal WeekendSurcharge { get; init; }
    public int WeekendDays { get; init; }
    public int WeekendPercent { get; init; }

    /// <summary>Distance fee for the car: km there and back × rate, +20% on mountain roads. Goes to the owner (see PricingService).</summary>
    public decimal DistanceFee { get; init; }

    /// <summary>Paid extras (child seat, full tank…). Goes to the owner like the car price (85%).</summary>
    public decimal AddOnsCost { get; init; }

    /// <summary>The owner's early-bird or last-minute deal: percent off the car cost after the long-rental discount.</summary>
    public DealKind DealKind { get; init; }
    public int DealPercent { get; init; }
    public decimal DealDiscount { get; init; }

    /// <summary>Everything before the promo code.</summary>
    public decimal Subtotal => VehicleCost - LongRentalDiscount - DealDiscount + DistanceFee + AddOnsCost + DriverCost + OutOfTownFee + ProtectionCost + DeliveryFee;

    /// <summary>What the customer pays (the deposit is separate because it's refunded).</summary>
    public decimal Total => Subtotal - PromoDiscount;

    /// <summary>
    /// Owner's share: 85% of the (discounted) vehicle cost and of the distance fee (it pays for the car's fuel and wear),
    /// plus the full delivery fee (they do the driving).
    /// </summary>
    public decimal OwnerPayout => PricingService.Payout(VehicleCost - LongRentalDiscount - DealDiscount + DistanceFee + AddOnsCost) + DeliveryFee;

    /// <summary>Driver's share: 90% of the driver cost, plus the whole out-of-town fee (it pays for their meals and lodging).</summary>
    public decimal DriverPayout => PricingService.DriverPayout(DriverCost) + OutOfTownFee;

    /// <summary>DriveMate keeps the rest. Promo codes are paid by DriveMate, so they lower this, not the partners' share.</summary>
    public decimal PlatformFee => Total - OwnerPayout - DriverPayout;
}

/// <summary>One protection plan's terms, as shown on the plan picker.</summary>
public record ProtectionPlanInfo(ProtectionPlan Plan, string Name, decimal PricePerDay, decimal Liability, string Description);

/// <summary>
/// DriveMate's pricing rules, kept in one place so the server is the only source of truth.
/// (The frontend can show an estimate, but the server always recalculates when booking.)
/// </summary>
public static class PricingService
{
    /// <summary>
    /// RETIRED: customers no longer pick a protection plan. Damage is covered by the owner's comprehensive insurance;
    /// the renter pays at most the car's insurance participation fee (Vehicle.InsuranceParticipationFee).
    /// Kept only so older bookings that bought a plan still show and add up correctly. New bookings are Basic at ₱0.
    /// </summary>
    public static readonly IReadOnlyList<ProtectionPlanInfo> Plans =
    [
        new(ProtectionPlan.Basic, "Basic", 0m, 20_000m, "Included. You pay up to ₱20,000 for damage."),
        new(ProtectionPlan.Standard, "Standard", 250m, 5_000m, "You pay up to ₱5,000 for damage."),
        new(ProtectionPlan.Premium, "Premium", 450m, 0m, "Zero liability: damage is fully covered."),
    ];

    /// <summary>Refundable deposit. Lower with a driver, since a DriveMate driver handles the car.</summary>
    public const decimal SelfDriveDeposit = 3_000m;
    public const decimal WithDriverDeposit = 1_000m;

    /// <summary>
    /// DriveMate's service fee on the vehicle cost (how the business earns money): owners keep 85%.
    /// (Older bookings' protection plan fees went to DriveMate; new bookings have none.)
    /// </summary>
    public const decimal PlatformFeeRate = 0.15m;

    /// <summary>
    /// DriveMate's lower fee on the driver cost: drivers keep 90%. Drivers give a full day of work for a smaller amount
    /// than a car earns, and with-driver trips are DriveMate's key offer, so the smaller cut helps recruit drivers.
    /// </summary>
    public const decimal DriverFeeRate = 0.10m;

    /// <summary>
    /// Out-of-town fee: trips WITH A DRIVER whose destination is outside the home province (Nueva Ecija) cost this
    /// much more per day. It goes fully to the driver for meals and lodging, so DriveMate takes no 15% from it.
    /// Self-drive trips don't pay it (the renter covers their own fuel and tolls).
    /// </summary>
    public const decimal OutOfTownFeePerDay = 500m;
    public const string HomeProvince = "Nueva Ecija";

    /// <summary>
    /// Distance fee: every trip pays for the kilometers the CAR travels, there and back from San Jose City, so a trip
    /// to Baguio costs more than one to Muñoz. Mountain roads (Cordillera, Sierra Madre) are harder on the car: +20%.
    /// It belongs to the car, not the driver, so the owner gets it (minus the usual 15% fee). Self-drive and driver trips alike.
    /// </summary>
    public const decimal DistanceRatePerKm = 15m;
    public const decimal MountainSurchargeRate = 0.20m;

    /// <summary>The distance fee to this destination (0 when unknown or in San Jose City itself).</summary>
    public static decimal DistanceFee(Place? destination)
    {
        if (destination?.Km is not { } km || km <= 0) return 0m;
        var fee = km * 2 * DistanceRatePerKm;
        return Math.Round(destination.Mountain ? fee * (1 + MountainSurchargeRate) : fee, 2);
    }

    /// <summary>True when a driver trip goes outside the home province.</summary>
    public static bool IsOutOfTown(bool withDriver, Place? destination) =>
        withDriver && destination is not null && destination.Province != HomeProvince;

    /// <summary>Long rentals are cheaper per day, like on Turo: 7+ days = weekly, 28+ days = monthly.</summary>
    public const int WeeklyDays = 7, MonthlyDays = 28;
    public const decimal WeeklyDiscountRate = 0.10m, MonthlyDiscountRate = 0.25m;

    public static decimal LongRentalRate(int days) =>
        days >= MonthlyDays ? MonthlyDiscountRate : days >= WeeklyDays ? WeeklyDiscountRate : 0m;

    /// <summary>An owner's share of a car cost after the fee, rounded to centavos.</summary>
    public static decimal Payout(decimal cost) => Math.Round(cost * (1 - PlatformFeeRate), 2);

    /// <summary>A driver's share of a driver cost after the (lower) driver fee, rounded to centavos.</summary>
    public static decimal DriverPayout(decimal cost) => Math.Round(cost * (1 - DriverFeeRate), 2);

    public static ProtectionPlanInfo PlanInfo(ProtectionPlan plan) => Plans.First(p => p.Plan == plan);

    /// <summary>
    /// Days = started 24-hour periods from pick-up to return, minimum 1. 8 AM to 8 AM two days later is 2 days;
    /// returning at 6 PM instead would start a third day (before, calendar days gave those hours away for free).
    /// </summary>
    public static int CalculateDays(DateTime start, DateTime end) =>
        Math.Max(1, (int)Math.Ceiling((end - start).TotalHours / 24));

    /// <summary>Late return: each started hour costs this share of the daily rate, up to a full day per day late.</summary>
    public const decimal LateHourRate = 0.10m;

    /// <summary>
    /// The late-return fee for a car returned at <paramref name="returnedAt"/> instead of <paramref name="end"/>.
    /// The daily rate is the booked car price per day. Every full day late costs a full day.
    /// </summary>
    public static decimal LateReturnFee(decimal vehicleCost, DateTime start, DateTime end, DateTime returnedAt)
    {
        if (returnedAt <= end) return 0m;
        var dailyRate = vehicleCost / CalculateDays(start, end);
        var hours = (int)Math.Ceiling((returnedAt - end).TotalHours);
        var fee = hours / 24 * dailyRate + Math.Min(hours % 24 * LateHourRate, 1m) * dailyRate;
        return Math.Round(fee, 2);
    }

    /// <summary>Holiday pricing: the car's daily price × the owner's percent, for each rental day on a peak date.</summary>
    public static decimal HolidaySurcharge(decimal pricePerDay, int percent, int peakDays) =>
        Math.Round(pricePerDay * percent / 100m * peakDays, 2);

    /// <summary>
    /// Total = vehicle cost − long-rental discount + distance + driver + protection + delivery (− promo, applied later).
    /// The discount only applies to the vehicle: drivers are paid their full daily rate.
    /// </summary>
    public static PriceQuote Quote(decimal vehiclePricePerDay, decimal? driverPricePerDay, DateTime start, DateTime end,
        ProtectionPlan plan = ProtectionPlan.Basic, decimal deliveryFee = 0m, bool outOfTown = false, decimal distanceFee = 0m,
        int holidayPercent = 0, int weekendPercent = 0, DealKind deal = DealKind.None, int dealPercent = 0)
    {
        var days = CalculateDays(start, end);
        var (peakDays, weekendDays) = HolidayCalendar.SplitDays(start, days, holidayPercent, weekendPercent);
        var surcharge = HolidaySurcharge(vehiclePricePerDay, holidayPercent, peakDays);
        var weekend = HolidaySurcharge(vehiclePricePerDay, weekendPercent, weekendDays);
        var vehicleCost = vehiclePricePerDay * days + surcharge + weekend;
        var longDiscount = Math.Round(vehicleCost * LongRentalRate(days), 2);
        var dealDiscount = deal == DealKind.None ? 0m : Math.Round((vehicleCost - longDiscount) * dealPercent / 100m, 2);
        var driverCost = (driverPricePerDay ?? 0m) * days;
        var protectionCost = PlanInfo(plan).PricePerDay * days;
        var deposit = driverPricePerDay is null ? SelfDriveDeposit : WithDriverDeposit;
        return new PriceQuote(days, vehicleCost, longDiscount, driverCost, protectionCost, deliveryFee, plan, deposit)
        {
            OutOfTownFee = outOfTown && driverPricePerDay is not null ? OutOfTownFeePerDay * days : 0m,
            DistanceFee = distanceFee,
            HolidaySurcharge = surcharge, PeakDays = peakDays, HolidayPercent = holidayPercent,
            WeekendSurcharge = weekend, WeekendDays = weekendDays, WeekendPercent = weekendPercent,
            DealKind = dealDiscount > 0 ? deal : DealKind.None, DealPercent = dealDiscount > 0 ? dealPercent : 0, DealDiscount = dealDiscount,
        };
    }
}
