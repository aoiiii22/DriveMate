using DriveMate.Server.Data;
using DriveMate.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Services;

/// <summary>Answers one question: may this customer book this kind of trip?</summary>
public interface ICustomerEligibility
{
    /// <summary>Null when the customer may book; otherwise the reason they can't.</summary>
    Task<ServiceError?> CheckAsync(string customerId, bool withDriver, DateTime tripEnd);
}

/// <summary>
/// SOLID: S = Single Responsibility. The trust &amp; safety rules for customers live here and nowhere else,
/// so changing them never means touching prices, payments or notifications.
/// </summary>
public class CustomerEligibility(AppDbContext db) : ICustomerEligibility
{
    public async Task<ServiceError?> CheckAsync(string customerId, bool withDriver, DateTime tripEnd)
    {
        // The customer's personal details (photo, phone, 18+, address, emergency contact, "About you")
        // must be filled in first, so owners know who they're renting to.
        var me = await db.Users.AsNoTracking().FirstAsync(u => u.Id == customerId);
        var details = await db.CustomerProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == customerId);
        if (CustomerDetails.Missing(me, details).Count > 0)
            return ServiceError.Forbidden("Please complete your personal details before booking.");

        // Every booking needs an admin-approved account.
        // Self-drive also needs the licence to be valid for the whole trip.
        // With a driver, an approved ID protects our drivers from riding with unverified strangers.
        var verification = await db.UserVerifications.AsNoTracking().FirstOrDefaultAsync(v => v.UserId == customerId);
        if (!withDriver)
        {
            if (verification?.Status != VerificationStatus.Approved)
                return ServiceError.Forbidden("Self-drive needs a verified driver's licence. Verify your account first.");
            if (verification.LicenseExpiry.Date < tripEnd.Date)
                return ServiceError.Forbidden("Your licence expires before this trip ends. Please update your verification.");
        }
        else if (verification?.Status != VerificationStatus.Approved)
        {
            return ServiceError.Forbidden(verification?.Status == VerificationStatus.Pending
                ? "Your ID is still being checked. You can book once an admin approves it."
                : "Trips with a driver need a verified ID. Verify your account first.");
        }
        return null;
    }
}
