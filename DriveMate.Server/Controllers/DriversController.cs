using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class DriversController(AppDbContext db) : ControllerBase
{
    /// <summary>Drivers who are switched on and have no overlapping booking for the dates. Best rated first.</summary>
    [HttpGet("available")]
    public async Task<ActionResult<List<DriverDto>>> GetAvailable([FromQuery] DriverAvailabilityQuery query)
    {
        var busyIds = db.Bookings.ActiveOverlapping(query.Start!.Value, query.End!.Value)
            .Where(b => b.DriverId != null)
            .Select(b => b.DriverId!.Value);
        var hiredIds = db.DriverHires.ActiveOverlapping(query.Start!.Value, query.End!.Value).Select(h => h.DriverId); // driver-only hires

        return await db.Drivers.AsNoTracking()
            .Where(d => d.IsAvailable && !busyIds.Contains(d.Id) && !hiredIds.Contains(d.Id))
            .OrderByDescending(d => d.Rating).ThenByDescending(d => d.YearsExperience)
            .Select(d => new DriverDto(d.Id, d.User!.FullName, d.User.ProfilePhotoUrl, d.Rating,
                d.YearsExperience, d.PricePerDay, d.IsAvailable, d.RatingCount))
            .ToListAsync();
    }

    /// <summary>
    /// Every driver with their status for the dates, for the booking form's dropdown: free drivers first (best rated),
    /// then drivers on a trip, then drivers not taking trips. Only free drivers can be booked (the booking check is unchanged).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<DriverOptionDto>>> ForDates([FromQuery] DriverAvailabilityQuery query)
    {
        // When each busy driver is free again (end of their last trip that overlaps these dates).
        var busyUntil = await db.Bookings.ActiveOverlapping(query.Start!.Value, query.End!.Value)
            .Where(b => b.DriverId != null)
            .GroupBy(b => b.DriverId!.Value)
            .Select(g => new { DriverId = g.Key, Until = g.Max(b => b.EndDate) })
            .ToDictionaryAsync(x => x.DriverId, x => x.Until);
        // Driver-only hires make a driver busy too.
        foreach (var h in await db.DriverHires.ActiveOverlapping(query.Start!.Value, query.End!.Value)
                     .GroupBy(h => h.DriverId).Select(g => new { DriverId = g.Key, Until = g.Max(h => h.EndDate) }).ToListAsync())
            busyUntil[h.DriverId] = busyUntil.TryGetValue(h.DriverId, out var u) && u > h.Until ? u : h.Until;

        var drivers = await db.Drivers.AsNoTracking()
            .Select(d => new { d.Id, d.User!.FullName, d.User.ProfilePhotoUrl, d.Rating, d.YearsExperience, d.PricePerDay, d.RatingCount, d.IsAvailable })
            .ToListAsync();

        return drivers
            .Select(d =>
            {
                var status = !d.IsAvailable ? "Off" : busyUntil.ContainsKey(d.Id) ? "OnTrip" : "Free";
                return new DriverOptionDto(d.Id, d.FullName, d.ProfilePhotoUrl, d.Rating, d.YearsExperience, d.PricePerDay,
                    d.RatingCount, status, status == "OnTrip" ? busyUntil[d.Id] : null);
            })
            .OrderBy(d => d.Status switch { "Free" => 0, "OnTrip" => 1, _ => 2 })
            .ThenByDescending(d => d.Rating).ThenByDescending(d => d.YearsExperience)
            .ToList();
    }

    /// <summary>What customers said about this driver (newest first).</summary>
    [HttpGet("{id:int}/reviews")]
    public async Task<ActionResult<List<ReviewDto>>> Reviews(int id) =>
        (await db.Reviews.AsNoTracking()
            .Where(r => r.DriverId == id && r.DriverStars != null)
            .OrderByDescending(r => r.CreatedAt).Take(20)
            .Select(r => new { r.Id, Stars = r.DriverStars!.Value, Comment = r.DriverComment ?? r.Comment, r.Customer!.FullName, r.CreatedAt })
            .ToListAsync())
        .Select(r => new ReviewDto(r.Id, r.Stars, r.Comment, ShortName(r.FullName), r.CreatedAt))
        .ToList();

    /// <summary>
    /// Every driver for the customers' "Drivers" list: best rated first, then most experienced.
    /// Only public facts (name, photo, stars, trips, price), never phone numbers or licence details.
    /// </summary>
    [HttpGet("directory")]
    public async Task<ActionResult<List<DriverCardDto>>> Directory()
    {
        var drivers = await db.Drivers.AsNoTracking()
            .OrderByDescending(d => d.Rating).ThenByDescending(d => d.YearsExperience)
            .Select(d => new
            {
                d.Id, d.User!.FullName, d.User.ProfilePhotoUrl, d.Rating, d.RatingCount, d.YearsExperience, d.PricePerDay, d.IsAvailable,
                Trips = d.Bookings.Count(b => b.Status == BookingStatus.Completed),
                // The newest written comment about this driver, for a one-line quote on the card.
                Latest = db.Reviews.Where(r => r.DriverId == d.Id && r.DriverStars != null && (r.DriverComment != null || r.Comment != null))
                    .OrderByDescending(r => r.CreatedAt).Select(r => r.DriverComment ?? r.Comment).FirstOrDefault(),
            })
            .ToListAsync();
        return drivers.Select(d => new DriverCardDto(d.Id, d.FullName, d.ProfilePhotoUrl, d.Rating, d.RatingCount,
            d.YearsExperience, d.PricePerDay, d.IsAvailable, d.Trips, d.Latest)).ToList();
    }

    /// <summary>One driver's public profile: facts, the 1★–5★ split and the latest 30 reviews with comments.</summary>
    [HttpGet("{id:int}/profile")]
    public async Task<ActionResult<DriverPublicProfileDto>> Profile(int id)
    {
        var d = await db.Drivers.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.User!.FullName, x.User.ProfilePhotoUrl, x.Rating, x.RatingCount, x.YearsExperience, x.PricePerDay, x.IsAvailable,
                x.User.CreatedAt, Trips = x.Bookings.Count(b => b.Status == BookingStatus.Completed),
            })
            .FirstOrDefaultAsync();
        if (d is null) return NotFound();

        var stars = await db.Reviews.AsNoTracking().Where(r => r.DriverId == id && r.DriverStars != null)
            .GroupBy(r => r.DriverStars!.Value).Select(g => new { Stars = g.Key, Count = g.Count() }).ToListAsync();
        var counts = new int[5];
        foreach (var s in stars) if (s.Stars is >= 1 and <= 5) counts[s.Stars - 1] = s.Count;

        var reviews = (await db.Reviews.AsNoTracking().Where(r => r.DriverId == id && r.DriverStars != null)
                .OrderByDescending(r => r.CreatedAt).Take(30)
                .Select(r => new { r.Id, Stars = r.DriverStars!.Value, Comment = r.DriverComment ?? r.Comment, r.Customer!.FullName, Vehicle = r.Vehicle!.Name, r.CreatedAt })
                .ToListAsync())
            .Select(r => new DriverReviewDto(r.Id, r.Stars, r.Comment, ShortName(r.FullName), r.Vehicle, DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc)))
            .ToList();

        return new DriverPublicProfileDto(d.Id, d.FullName, d.ProfilePhotoUrl, d.Rating, d.RatingCount, d.YearsExperience, d.PricePerDay,
            d.IsAvailable, d.Trips, DateTime.SpecifyKind(d.CreatedAt, DateTimeKind.Utc), counts, reviews);
    }

    /// <summary>"Jhodel Sumaway" → "Jhodel S.": enough to feel real, without showing a customer's full name to everyone.</summary>
    private static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch { 0 => "Customer", 1 => parts[0], _ => $"{parts[0]} {parts[^1][0]}." };
    }
}
