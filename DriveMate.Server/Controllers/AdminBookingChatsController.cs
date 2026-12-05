using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>One booking's chat as admins see it in the list.</summary>
public record BookingChatDto(int BookingId, string CarName, string CustomerName, string OwnerName, string? DriverName,
    BookingStatus Status, DateTime StartDate, DateTime EndDate, int MessageCount, string LastMessage, string LastSenderName, DateTime LastAt);

/// <summary>
/// Read-only view of booking chats (customer, owner, driver) for admins, e.g. to settle a complaint.
/// Admins can't write in these chats, and every opened chat is saved in the activity log,
/// so the people in the booking keep their privacy unless there is a reason to look.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/booking-chats")]
public class AdminBookingChatsController(AppDbContext db, Auditor audit) : ControllerBase
{
    /// <summary>How long one "opened the chat" entry covers. The chat refreshes every 10 seconds; we log once, not every refresh.</summary>
    private static readonly TimeSpan LogWindow = TimeSpan.FromMinutes(30);

    /// <summary>Every booking that has messages, newest activity first. Optional search by booking #, car or person.</summary>
    [HttpGet]
    public async Task<List<BookingChatDto>> List([FromQuery] string? search)
    {
        // Small table, so read it and group in memory: simple and works on SQLite (same as the support inbox).
        var messages = await db.Messages.AsNoTracking()
            .Select(m => new { m.BookingId, m.Id, m.Body, m.CreatedAt, SenderName = m.Sender!.FullName })
            .ToListAsync();
        var ids = messages.Select(m => m.BookingId).Distinct().ToList();
        var bookings = await db.Bookings.AsNoTracking().Where(b => ids.Contains(b.Id))
            .Select(b => new
            {
                b.Id, CarName = b.Vehicle!.Name, CustomerName = b.Customer!.FullName, OwnerName = b.Vehicle.Owner!.FullName,
                DriverName = b.Driver != null ? b.Driver.User!.FullName : null, b.Status, b.StartDate, b.EndDate,
            })
            .ToDictionaryAsync(b => b.Id);

        var term = search?.Trim().TrimStart('#') ?? "";
        return messages.GroupBy(m => m.BookingId)
            .Where(g => bookings.ContainsKey(g.Key))
            .Select(g =>
            {
                var b = bookings[g.Key];
                var last = g.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).First();
                return new BookingChatDto(b.Id, b.CarName, b.CustomerName, b.OwnerName, b.DriverName, b.Status, b.StartDate, b.EndDate,
                    g.Count(), last.Body, last.SenderName, last.CreatedAt);
            })
            .Where(c => term.Length == 0
                || c.BookingId.ToString() == term
                || new[] { c.CarName, c.CustomerName, c.OwnerName, c.DriverName ?? "" }.Any(s => s.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(c => c.LastAt)
            .ToList();
    }

    /// <summary>Read one booking's chat (oldest first). Saved in the activity log at most once per admin per booking every 30 minutes.</summary>
    [HttpGet("{bookingId:int}")]
    public async Task<ActionResult<List<MessageDto>>> Open(int bookingId)
    {
        var booking = await db.Bookings.AsNoTracking().Where(b => b.Id == bookingId)
            .Select(b => new { b.CustomerId, CustomerName = b.Customer!.FullName, CarName = b.Vehicle!.Name })
            .FirstOrDefaultAsync();
        if (booking is null) return NotFound();

        var me = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var details = $"Booking #{bookingId} ({booking.CarName})";
        var since = DateTime.UtcNow - LogWindow;
        if (!await db.AuditLogs.AnyAsync(a => a.ActorId == me && a.Action == "BookingChatViewed" && a.Details == details && a.CreatedAt > since))
        {
            audit.Log("BookingChatViewed", booking.CustomerId, booking.CustomerName, details);
            await db.SaveChangesAsync();
        }

        // Same shape as the chat the people in the booking see; "Mine" is always false (admins only read).
        return await db.Messages.AsNoTracking()
            .Where(m => m.BookingId == bookingId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .Select(m => new MessageDto(m.Id, m.Sender!.FullName,
                m.SenderId == m.Booking!.CustomerId ? "Customer"
                    : m.SenderId == m.Booking.Vehicle!.OwnerId ? "Owner" : "Driver",
                false, m.Body, m.CreatedAt))
            .ToListAsync();
    }
}
