using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

// ---------------------------------------------------------------------------------------------
// SOLID: D = Dependency Inversion, I = Interface Segregation.
// Controllers and services ask for these small contracts (interfaces), not for one exact class.
// Program.cs decides which class fills each contract, so a class can be swapped (e.g. a fake in a
// test, or cloud storage instead of a local folder) without editing the code that uses it.
// Each interface only has what its users need (no "do everything" interface).
// ---------------------------------------------------------------------------------------------

/// <summary>Sends in-app notifications. Implemented by <see cref="Notifier"/>.</summary>
public interface INotifier
{
    /// <summary>One notification to one user. "page" says which screen it opens in the app.</summary>
    void Send(string? userId, string title, string body, string page, int? bookingId = null);

    /// <summary>Tells the customer, the vehicle owner and the driver about a booking, except whoever caused it.</summary>
    void BookingParties(BookingParties parties, string? exceptUserId, string title, string body, string? page = null);
}

/// <summary>Keeps uploaded photos. Implemented by <see cref="FileStorage"/> (a private folder on disk).</summary>
public interface IFileStorage
{
    /// <summary>Saves the upload and returns the database row (not yet added to the DbContext), or null if it isn't an image.</summary>
    Task<StoredFile?> SaveAsync(IFormFile upload, string userId, int? bookingId, CancellationToken ct);

    /// <summary>Where the stored file is on disk.</summary>
    string FullPath(StoredFile file);

    /// <summary>Removes a stored file.</summary>
    void Delete(StoredFile file);
}

/// <summary>Creates login tokens (JWTs). Implemented by <see cref="TokenService"/>.</summary>
public interface ITokenService
{
    /// <param name="impersonator">Set when a super admin is viewing the app as <paramref name="user"/>.</param>
    /// <param name="loginAt">When the session began (kept on refresh). Empty = now.</param>
    (string Token, DateTime ExpiresAt) Create(AppUser user, IEnumerable<string> roles, AppUser? impersonator = null, DateTimeOffset? loginAt = null);
}

/// <summary>
/// Works out trip prices. Implemented by <see cref="PriceCalculator"/>, which uses the rules in <see cref="PricingService"/>.
/// </summary>
public interface IPriceCalculator
{
    PriceQuote Quote(decimal vehiclePricePerDay, decimal? driverPricePerDay, DateTime start, DateTime end,
        decimal deliveryFee = 0m, bool outOfTown = false, decimal distanceFee = 0m, int holidayPercent = 0, int weekendPercent = 0,
        DealKind deal = DealKind.None, int dealPercent = 0);

    /// <summary>The distance fee for the car to this destination (km there and back, +20% on mountain roads).</summary>
    decimal DistanceFee(Place? destination);

    /// <summary>True when a driver trip goes outside the home province (adds the out-of-town fee).</summary>
    bool IsOutOfTown(bool withDriver, Place? destination);

    /// <summary>Weekly / monthly discount rate for this many days.</summary>
    decimal LongRentalRate(int days);
}

/// <summary>The price rules stay in PricingService (one source of truth); this class lets them be injected.</summary>
public class PriceCalculator : IPriceCalculator
{
    public PriceQuote Quote(decimal vehiclePricePerDay, decimal? driverPricePerDay, DateTime start, DateTime end,
        decimal deliveryFee = 0m, bool outOfTown = false, decimal distanceFee = 0m, int holidayPercent = 0, int weekendPercent = 0,
        DealKind deal = DealKind.None, int dealPercent = 0) =>
        PricingService.Quote(vehiclePricePerDay, driverPricePerDay, start, end, deliveryFee: deliveryFee, outOfTown: outOfTown,
            distanceFee: distanceFee, holidayPercent: holidayPercent, weekendPercent: weekendPercent, deal: deal, dealPercent: dealPercent);

    public decimal DistanceFee(Place? destination) => PricingService.DistanceFee(destination);

    public bool IsOutOfTown(bool withDriver, Place? destination) => PricingService.IsOutOfTown(withDriver, destination);

    public decimal LongRentalRate(int days) => PricingService.LongRentalRate(days);
}
