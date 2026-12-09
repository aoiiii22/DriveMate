using System.Globalization;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;

namespace DriveMate.Server.Services;

/// <summary>One booking's money from a partner's point of view.</summary>
/// <param name="LateCancelled">Cancelled late by the customer: the partner still gets their share of what was kept.</param>
/// <param name="Penalty">The owner cancelled a paid booking: taken off their earnings on <paramref name="PenaltyDate"/>.</param>
public record EarningRow(BookingStatus Status, DateTime EndDate, decimal Payout, decimal FeePaid, decimal DepositDeduction,
    bool LateCancelled, decimal Penalty = 0m, DateTime? PenaltyDate = null);

/// <summary>Turns a partner's bookings into the numbers on the earnings dashboard.</summary>
public static class EarningsCalculator
{
    /// <param name="feeRate">The partner's fee: <see cref="PricingService.PlatformFeeRate"/> for owners,
    /// <see cref="PricingService.DriverFeeRate"/> for drivers.</param>
    public static EarningsDto Summarize(IReadOnlyCollection<EarningRow> rows, DateTime today, decimal feeRate)
    {
        // Money counts as "earned" once the trip is completed (or was cancelled late, which pays a share).
        // For a late cancellation, the fee is the partner's fee on the kept part, e.g. for an owner: payout / 85% × 15%.
        var done = rows.Where(r => r.Status == BookingStatus.Completed || (r.Status == BookingStatus.Cancelled && r.LateCancelled))
            .Select(r => r.LateCancelled
                ? r with { FeePaid = Math.Round(r.Payout / (1 - feeRate) * feeRate, 2) }
                : r)
            .ToList();
        var upcoming = rows.Where(r => r.Status is BookingStatus.Confirmed or BookingStatus.Ongoing).Sum(r => r.Payout);
        var monthStart = new DateTime(today.Year, today.Month, 1);
        // Owner cancellation penalties come off earnings in the month they happened.
        var penalties = rows.Where(r => r.Penalty > 0).Select(r => (Amount: r.Penalty, Date: r.PenaltyDate ?? today)).ToList();

        // Last 6 months, oldest first, including months with zero trips.
        var months = Enumerable.Range(0, 6)
            .Select(i => monthStart.AddMonths(i - 5))
            .Select(m =>
            {
                var inMonth = done.Where(r => r.EndDate >= m && r.EndDate < m.AddMonths(1)).ToList();
                return new MonthEarningsDto(m.ToString("MMM yyyy", CultureInfo.InvariantCulture),
                    inMonth.Sum(r => r.Payout + r.DepositDeduction)
                        - penalties.Where(p => p.Date >= m && p.Date < m.AddMonths(1)).Sum(p => p.Amount), inMonth.Count);
            })
            .ToList();

        return new EarningsDto(
            Earned: done.Sum(r => r.Payout + r.DepositDeduction) - penalties.Sum(p => p.Amount),
            Upcoming: upcoming,
            ThisMonth: months[^1].Earned,
            PlatformFees: done.Sum(r => r.FeePaid),
            DepositDeductions: done.Sum(r => r.DepositDeduction),
            CompletedTrips: done.Count,
            Months: months,
            Penalties: penalties.Sum(p => p.Amount));
    }
}
