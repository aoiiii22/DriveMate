using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>
/// One conversation in the chat box. Key is "support" or "booking-12".
/// LastSeen: my last message has been read by the other side. Closed: the trip is over (chat stays readable).
/// </summary>
public record ChatSummaryDto(string Key, int? BookingId, string Title, string Subtitle, string? PhotoUrl,
    string? LastMessage, bool LastMine, bool LastSeen, DateTime? LastAt, int Unread, bool Closed);

/// <summary>
/// The chat box (bottom-right bubble): every conversation the user has, like a shop app's inbox.
/// DriveMate Support first, then booking chats (with the owner, driver or customer), newest first.
/// Owners can only be messaged about a booking, so deals stay inside DriveMate.
/// </summary>
[ApiController]
[Authorize]
[Route("api/chats")]
public class ChatsController(AppDbContext db) : ControllerBase
{
    /// <summary>Bookings still in progress get a chat even before anyone has written.</summary>
    private static readonly BookingStatus[] Active =
        [BookingStatus.AwaitingApproval, BookingStatus.Pending, BookingStatus.Confirmed, BookingStatus.Ongoing];

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<List<ChatSummaryDto>> List()
    {
        var uid = UserId;
        var chats = new List<ChatSummaryDto>();
        // Admins answer support chats from their Chats tab, so they don't get a "DriveMate Support" chat.
        if (!User.IsInRole(Roles.Admin)) chats.Add(await SupportChat(uid));
        chats.AddRange((await BookingChats(uid)).OrderByDescending(c => c.LastAt ?? DateTime.MinValue));
        return chats;
    }

    /// <summary>The number on the chat bubble: unread messages across all conversations.</summary>
    [HttpGet("unread-count")]
    public async Task<int> UnreadCount() => (await List()).Sum(c => c.Unread);

    private async Task<ChatSummaryDto> SupportChat(string uid)
    {
        var last = await db.SupportMessages.AsNoTracking()
            .Where(m => m.ThreadUserId == uid)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Select(m => new { m.Body, m.FromStaff, m.ReadAt, m.CreatedAt })
            .FirstOrDefaultAsync();
        var unread = await db.SupportMessages.CountAsync(m => m.ThreadUserId == uid && m.FromStaff && m.ReadAt == null);
        return new ChatSummaryDto("support", null, "DriveMate Support", "Bookings, payments or your account", null,
            last?.Body, last is { FromStaff: false }, last is { FromStaff: false, ReadAt: not null }, last?.CreatedAt, unread, false);
    }

    private async Task<List<ChatSummaryDto>> BookingChats(string uid)
    {
        var bookings = await db.Bookings.AsNoTracking().InvolvingUser(uid)
            .Where(b => Active.Contains(b.Status) || b.Messages.Any())
            .Select(b => new
            {
                b.Id, b.Status, b.CustomerId, Customer = b.Customer!.FullName,
                b.Vehicle!.OwnerId, Owner = b.Vehicle.Owner!.FullName, Car = b.Vehicle.Name, b.Vehicle.ImageUrl,
                DriverUserId = b.Driver != null ? b.Driver.UserId : null,
                DriverName = b.Driver != null ? b.Driver.User!.FullName : null,
            })
            .ToListAsync();
        if (bookings.Count == 0) return [];

        var ids = bookings.Select(b => b.Id).ToList();
        var messages = (await db.Messages.AsNoTracking().Where(m => ids.Contains(m.BookingId))
                .Select(m => new { m.BookingId, m.SenderId, m.Body, m.CreatedAt }).ToListAsync())
            .ToLookup(m => m.BookingId);
        var reads = (await db.ChatReads.AsNoTracking().Where(r => ids.Contains(r.BookingId))
                .Select(r => new { r.BookingId, r.UserId, r.LastReadAt }).ToListAsync())
            .ToLookup(r => r.BookingId);

        return bookings.Select(b =>
        {
            // The chat is named after the people I'm talking to, like a seller's name in a shop app.
            var others = new List<string>();
            if (b.CustomerId != uid) others.Add(b.Customer);
            if (b.OwnerId != uid) others.Add(b.Owner);
            if (b.DriverName is not null && b.DriverUserId != uid) others.Add($"{b.DriverName} (driver)");

            var myRead = reads[b.Id].FirstOrDefault(r => r.UserId == uid)?.LastReadAt;
            var othersRead = reads[b.Id].Where(r => r.UserId != uid).Select(r => (DateTime?)r.LastReadAt).Max();
            var last = messages[b.Id].MaxBy(m => m.CreatedAt);
            var unread = messages[b.Id].Count(m => m.SenderId != uid && (myRead is null || m.CreatedAt > myRead));
            var mine = last?.SenderId == uid;

            return new ChatSummaryDto($"booking-{b.Id}", b.Id, string.Join(", ", others.Distinct()), $"#{b.Id} · {b.Car}",
                b.ImageUrl, last?.Body, mine, mine && othersRead >= last!.CreatedAt, last?.CreatedAt, unread,
                !Active.Contains(b.Status));
        }).ToList();
    }
}

/// <summary>Remembers when someone last opened a booking chat (for unread numbers and "Seen").</summary>
internal static class ChatReadMarks
{
    public static async Task MarkReadAsync(AppDbContext db, int bookingId, string userId)
    {
        var row = await db.ChatReads.FirstOrDefaultAsync(r => r.BookingId == bookingId && r.UserId == userId);
        if (row is null) db.ChatReads.Add(new ChatRead { BookingId = bookingId, UserId = userId, LastReadAt = DateTime.UtcNow });
        else row.LastReadAt = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Two refreshes at the same moment both tried to add the row; the other one won, which is fine.
        }
    }
}
