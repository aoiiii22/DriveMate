using DriveMate.Server.Data;
using DriveMate.Server.DTOs;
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

        return await db.Drivers.AsNoTracking()
            .Where(d => d.IsAvailable && !busyIds.Contains(d.Id))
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
        await db.Reviews.AsNoTracking()
            .Where(r => r.DriverId == id && r.DriverStars != null)
            .OrderByDescending(r => r.CreatedAt).Take(20)
            .Select(r => new ReviewDto(r.Id, r.DriverStars!.Value, r.Comment, r.Customer!.FullName, r.CreatedAt))
            .ToListAsync();
}
