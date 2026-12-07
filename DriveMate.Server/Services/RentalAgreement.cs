namespace DriveMate.Server.Services;

/// <summary>
/// The rental agreement customers accept when booking. When the text changes, bump Version,
/// so each booking records exactly which terms the customer agreed to.
/// </summary>
public static class RentalAgreement
{
    public const string Version = "2026-12e";

    public static readonly IReadOnlyList<string> Terms =
    [
        "The renter must hold a valid driver's licence for self-drive trips and carry it while driving.",
        "Pick-up and return happen at the agreed place and time. A day is 24 hours from the pick-up time. A late return costs 10% of the daily rate for each started hour late, up to a full day per day.",
        "Return the vehicle with the same fuel level. Missing fuel is deducted from the security deposit.",
        "Every DriveMate car has comprehensive insurance arranged by its owner. For damage during the trip, the renter pays what the insurance doesn't cover, up to the participation fee shown on the car page. The renter pays the full cost if the damage comes from breaking this agreement (e.g. drunk driving or an unlisted driver).",
        "Traffic violations, tolls and parking fees during the trip are the renter's responsibility.",
        "No smoking, no illegal use, and no driving outside Luzon without the owner's written consent.",
        "Paying the deposit by GCash, Maya or bank transfer adds a deposit handling fee (2.5% of the deposit, the payment company's fee), which is not refunded unless the owner cancels. A card hold or cash has no such fee.",
        "The security deposit is refunded after the owner checks the returned vehicle, minus any listed charges. If the owner lists none within 3 days, it is refunded automatically (minus any late-return fee).",
        "A trip not started within 6 hours of the pick-up time is a no-show and is treated like a late cancellation.",
        "The owner may cancel before the trip starts, with a reason; the renter then gets a full refund. For a paid booking, the owner is charged the payment fees plus 500 pesos from their earnings, and the renter also gets the deposit handling fee back.",
        "Cancelling 48 hours or more before pick-up is free, except the payment company's fee (2.5% of the rental paid online), which is not refunded. Later than that, 50% of the car and driver price is kept (for cash bookings, the booking fee). The deposit is always refunded.",
        "Unpaid bookings are cancelled automatically after 30 minutes.",
        "The owner (or the driver) confirms the hand-over and the return in the app.",
    ];
}
