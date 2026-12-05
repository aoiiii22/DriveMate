using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

public record MoneyKpis(
    decimal GrossBookingValue, decimal Commission, decimal ProtectionFees, decimal PromoCost, decimal DriveMateNet,
    decimal UpcomingCommission);

public record MonthKpi(string Month, int CompletedBookings, decimal GrossBookingValue, decimal Commission);

public record KpiDto(
    // Users and supply
    int RegisteredUsers, int Customers, int Owners, int Drivers, int AvailableCars, int FeaturedCars,
    // Bookings
    int CompletedBookings, int PaidBookings, int StartedBookings, double StartedToPaidRate,
    // Money (completed bookings, like the deck: "15% of each completed booking")
    decimal CommissionRate, MoneyKpis Money,
    // Average booking value: car only vs car with driver (paid, not cancelled)
    decimal? AverageCarOnly, int CarOnlyCount, decimal? AverageWithDriver, int WithDriverCount,
    // Satisfaction
    double? AverageCarRating, int ReviewCount, double? Csat, double? CsatSatisfiedShare, int CsatResponses,
    int? Nps, int Promoters, int Passives, int Detractors,
    // Loyalty
    int CustomersWithPaidBooking, int RepeatCustomers, double? RepeatRate,
    IReadOnlyList<MonthKpi> Months);

/// <summary>
/// The venture deck's KPIs for admins: registered users, available cars, successful bookings, monthly revenue,
/// 15% commission, customer satisfaction (CSAT, NPS), repeat customers, conversion, and the average booking value
/// "car only" vs "car with driver". Everything is calculated from real data on each request.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/kpis")]
public class KpiController(AppDbContext db, UserManager<AppUser> users) : ControllerBase
{
    [HttpGet]
    public async Task<KpiDto> Get()
    {
        var rate = PricingService.PlatformFeeRate;

        // ---------- Users and cars ----------
        var registered = await db.Users.CountAsync();
        var owners = (await users.GetUsersInRoleAsync(Roles.Owner)).Count;
        var drivers = (await users.GetUsersInRoleAsync(Roles.Driver)).Count;
        var customers = (await users.GetUsersInRoleAsync(Roles.Customer)).Count;
        var now = DateTime.UtcNow;
        var availableCars = await db.Vehicles.CountAsync(v => v.IsAvailable);
        var featuredCars = await db.Vehicles.CountAsync(v => v.IsAvailable && v.FeaturedUntil != null && v.FeaturedUntil > now);

        // ---------- Bookings (read once; a student-scale table) ----------
        var bookings = await db.Bookings.AsNoTracking()
            .Select(b => new
            {
                b.CustomerId, b.Status, b.IsPaid, b.WithDriver, b.EndDate,
                b.VehicleCost, b.LongRentalDiscount, b.DriverCost, b.ProtectionCost, b.PromoDiscount, b.TotalPrice,
            })
            .ToListAsync();

        decimal Commission(decimal vehicle, decimal longDiscount, decimal driver) => Math.Round((vehicle - longDiscount + driver) * rate, 2);

        var completed = bookings.Where(b => b.Status == BookingStatus.Completed).ToList();
        var paid = bookings.Where(b => b.IsPaid && b.Status != BookingStatus.Cancelled).ToList();
        var upcomingPaid = paid.Where(b => b.Status is BookingStatus.Confirmed or BookingStatus.Ongoing).ToList();

        var commission = completed.Sum(b => Commission(b.VehicleCost, b.LongRentalDiscount, b.DriverCost));
        var protection = completed.Sum(b => b.ProtectionCost);
        var promo = completed.Sum(b => b.PromoDiscount);
        var money = new MoneyKpis(
            GrossBookingValue: completed.Sum(b => b.TotalPrice),
            Commission: commission,
            ProtectionFees: protection,
            PromoCost: promo,
            DriveMateNet: commission + protection - promo,
            UpcomingCommission: upcomingPaid.Sum(b => Commission(b.VehicleCost, b.LongRentalDiscount, b.DriverCost)));

        var carOnly = paid.Where(b => !b.WithDriver).ToList();
        var withDriver = paid.Where(b => b.WithDriver).ToList();

        // Conversion we CAN measure: bookings started (any status) that were paid. Website visits aren't counted.
        var started = bookings.Count;
        var paidEver = bookings.Count(b => b.IsPaid);

        // ---------- Satisfaction ----------
        var reviews = await db.Reviews.AsNoTracking().Select(r => new { r.Stars, r.Csat, r.Nps }).ToListAsync();
        var csat = reviews.Where(r => r.Csat != null).Select(r => r.Csat!.Value).ToList();
        var nps = reviews.Where(r => r.Nps != null).Select(r => r.Nps!.Value).ToList();
        int promoters = nps.Count(n => n >= 9), detractors = nps.Count(n => n <= 6), passives = nps.Count - promoters - detractors;

        // ---------- Repeat customers: 2+ paid, not-cancelled bookings ----------
        var perCustomer = paid.GroupBy(b => b.CustomerId).Select(g => g.Count()).ToList();
        var repeat = perCustomer.Count(n => n >= 2);

        // ---------- Last 6 months (by the month the trip ended, Philippine time) ----------
        var thisMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var months = Enumerable.Range(0, 6).Select(i => thisMonth.AddMonths(i - 5)).Select(m =>
        {
            var inMonth = completed.Where(b => b.EndDate >= m && b.EndDate < m.AddMonths(1)).ToList();
            return new MonthKpi(m.ToString("yyyy-MM"), inMonth.Count, inMonth.Sum(b => b.TotalPrice),
                inMonth.Sum(b => Commission(b.VehicleCost, b.LongRentalDiscount, b.DriverCost)));
        }).ToList();

        return new KpiDto(
            registered, customers, owners, drivers, availableCars, featuredCars,
            completed.Count, paid.Count, started, started == 0 ? 0 : Math.Round((double)paidEver / started, 3),
            rate, money,
            carOnly.Count == 0 ? null : Math.Round(carOnly.Average(b => b.TotalPrice), 2), carOnly.Count,
            withDriver.Count == 0 ? null : Math.Round(withDriver.Average(b => b.TotalPrice), 2), withDriver.Count,
            reviews.Count == 0 ? null : Math.Round(reviews.Average(r => r.Stars), 2), reviews.Count,
            csat.Count == 0 ? null : Math.Round(csat.Average(), 2),
            csat.Count == 0 ? null : Math.Round((double)csat.Count(c => c >= 4) / csat.Count, 3), csat.Count,
            nps.Count == 0 ? null : (int)Math.Round(100.0 * (promoters - detractors) / nps.Count), promoters, passives, detractors,
            perCustomer.Count, repeat, perCustomer.Count == 0 ? null : Math.Round((double)repeat / perCustomer.Count, 3),
            months);
    }
}
