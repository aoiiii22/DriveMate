using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>What is kept when a customer cancels a paid booking, and who gets it.</summary>
/// <param name="Late">True for a late cancellation (50% kept); false when only the payment fee was kept.</param>
public record CancellationSplit(decimal Kept, decimal OwnerPayout, decimal DriverPayout, decimal PlatformFee, bool Late);

/// <summary>
/// DriveMate's cancellation policy, in one place so the server, the booking list and the tests agree:
/// - Unpaid (Pending) bookings: always free, nothing was paid.
/// - 48 hours or more before pick-up: free, everything is refunded except the payment company's fee
///   (2.5% of the rental paid online), which DriveMate can't get back. The deposit handling fee isn't refunded either.
/// - Later than that: 50% of the rental (car + driver) is kept and split like a normal trip
///   (85% to the owner and 90% to the driver; DriveMate keeps the rest). Delivery and out-of-town fees are refunded (nothing was delivered or driven).
///   Cash bookings only paid DriveMate's booking fee online, so that fee is kept instead.
/// The security deposit is always refunded.
/// </summary>
public static class CancellationPolicy
{
    public const int FreeHours = 48;
    public const decimal LateShare = 0.5m;

    /// <summary>
    /// What the payment company (GCash, Maya, card...) charges per payment. An estimate: check your provider's rate.
    /// It isn't given back when a payment is refunded, so it's kept on free cancellations.
    /// </summary>
    public const decimal PaymentFeeRate = 0.025m;

    /// <summary>On top of the lost payment fee, an owner who cancels a paid booking pays this (from their earnings).</summary>
    public const decimal OwnerCancelPenalty = 500m;

    public static bool IsFree(DateTime start, DateTime now) => start - now >= TimeSpan.FromHours(FreeHours);

    /// <summary>
    /// The rental part that went through the payment company: the rental total online, or only DriveMate's booking fee
    /// for cash. (The deposit's own fee is paid by the customer as the deposit handling fee; see <see cref="DepositFee"/>.)
    /// </summary>
    public static decimal PaidOnline(PaymentMethod? method, decimal totalPrice, decimal bookingFee) => method switch
    {
        null => 0m,
        PaymentMethod.CashOnPickup => bookingFee,
        PaymentMethod.OwnerGCash => 0m, // everything goes to the owner at pick-up
        _ => totalPrice,
    };

    /// <summary>
    /// Deposit handling fee: paying the deposit by GCash, Maya or bank transfer costs the payment company's fee, and the
    /// deposit is given back, so the customer pays that fee. Not refunded (except when the owner cancels).
    /// A card only holds the deposit and cash goes to the owner, so those have no fee.
    /// </summary>
    public static decimal DepositFee(PaymentMethod? method, decimal deposit) =>
        method is PaymentMethod.GCash or PaymentMethod.Maya or PaymentMethod.BankTransfer
            ? Math.Round(deposit * PaymentFeeRate, 2)
            : 0m;

    /// <summary>The payment company's fee on a paid booking (0 if nothing was paid yet).</summary>
    public static decimal PaymentFee(Booking b) => b.Status is BookingStatus.Confirmed or BookingStatus.Ongoing or BookingStatus.Completed
        ? Math.Round(PaidOnline(b.PaymentMethod, b.TotalPrice, b.PlatformFee) * PaymentFeeRate, 2)
        : 0m;

    /// <summary>
    /// What an owner is charged for cancelling this booking now (0 if unpaid): the lost payment fee, the deposit handling
    /// fee (refunded to the customer, since it isn't their fault) and the penalty.
    /// </summary>
    public static decimal OwnerPenalty(Booking b) =>
        b.Status == BookingStatus.Confirmed ? PaymentFee(b) + b.DepositFee + OwnerCancelPenalty : 0m;

    /// <summary>The amount kept if the customer cancelled at <paramref name="now"/> (0 if nothing would be kept).</summary>
    public static decimal FeeIfCancelled(Booking b, DateTime now) => Split(b, now)?.Kept ?? 0m;

    public static CancellationSplit? Split(Booking b, DateTime now) =>
        Split(b.Status, b.PaymentMethod, b.StartDate, b.VehicleCost - b.LongRentalDiscount - b.DealDiscount, b.DriverCost, b.PlatformFee,
            PaidOnline(b.PaymentMethod, b.TotalPrice, b.PlatformFee), now);

    /// <summary>What is kept if the customer cancels at <paramref name="now"/>, or null if nothing is (unpaid booking).</summary>
    public static CancellationSplit? Split(BookingStatus status, PaymentMethod? method, DateTime start,
        decimal carCost, decimal driverCost, decimal bookingFee, decimal paidOnline, DateTime now)
    {
        if (status != BookingStatus.Confirmed) return null;

        // Free cancellation: everything back except the payment company's fee (all of it to DriveMate, which paid it).
        if (IsFree(start, now))
        {
            var fee = Math.Round(paidOnline * PaymentFeeRate, 2);
            return fee > 0 ? new CancellationSplit(fee, 0m, 0m, fee, Late: false) : null;
        }

        // Owner's GCash: nothing was paid yet, so there is nothing to keep.
        if (method == PaymentMethod.OwnerGCash) return null;

        // Cash on pick-up: only the booking fee was paid online, and it is DriveMate's.
        if (method == PaymentMethod.CashOnPickup) return new CancellationSplit(bookingFee, 0m, 0m, bookingFee, Late: true);

        var car = Math.Round(carCost * LateShare, 2);
        var driver = Math.Round(driverCost * LateShare, 2);
        var owner = PricingService.Payout(car);
        var driverPay = PricingService.DriverPayout(driver);
        return new CancellationSplit(car + driver, owner, driverPay, car + driver - owner - driverPay, Late: true);
    }

    /// <summary>
    /// Cancels a booking by the customer's choice (or a no-show) at <paramref name="now"/>: the deposit is refunded and,
    /// the kept amount and everyone's share of it are saved. Returns the split, or null if nothing was kept.
    /// </summary>
    public static CancellationSplit? Apply(Booking b, DateTime now)
    {
        var split = Split(b, now);
        b.Status = BookingStatus.Cancelled;
        b.CancelledAt = now;
        if (b.DepositStatus == DepositStatus.Held) b.DepositStatus = DepositStatus.Refunded;
        if (split is not null)
        {
            // The partners' and DriveMate's shares become their share of what was kept.
            b.CancellationFee = split.Kept;
            b.OwnerPayout = split.OwnerPayout;
            b.DriverPayout = split.DriverPayout;
            b.PlatformFee = split.PlatformFee;
        }
        return split;
    }
}
