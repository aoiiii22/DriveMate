using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DriveMate.Server.Controllers;

/// <summary>Seen: my message has been read by the other side (the team, or the user).</summary>
public record SupportMessageDto(int Id, string SenderName, bool FromStaff, bool Mine, string Body, DateTime CreatedAt, bool Seen = false);

public record SupportThreadDto(string UserId, string UserName, string Email, string Role, string LastMessage, bool LastFromStaff,
    DateTime LastAt, int Unread);

public class SupportMessageRequest
{
    [Required(ErrorMessage = "Type a message first."), MaxLength(1000)]
    public string Body { get; set; } = string.Empty;
}

/// <summary>
/// Support chat with DriveMate (venture deck: "in-app customer support chat"), separate from booking chats.
/// Each signed-in user has one conversation with the DriveMate team. Refreshed by polling, like booking messages.
/// </summary>
[ApiController]
[Authorize]
[Route("api/support")]
public class SupportController(AppDbContext db, INotifier notifier, UserManager<AppUser> users) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    /// <summary>My conversation with DriveMate. Opening it marks the team's replies as read.</summary>
    [HttpGet]
    public async Task<List<SupportMessageDto>> Mine()
    {
        var uid = UserId;
        // A super admin "viewing as" this person may read, but shouldn't mark replies as read for them.
        if (User.FindFirstValue(TokenService.ImpersonatorIdClaim) is null)
            await db.SupportMessages.Where(m => m.ThreadUserId == uid && m.FromStaff && m.ReadAt == null)
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.ReadAt, DateTime.UtcNow));
        return await SupportThreads.Messages(db, uid, staffView: false);
    }

    [HttpPost]
    public async Task<ActionResult<SupportMessageDto>> Send(SupportMessageRequest request)
    {
        if (User.FindFirstValue(TokenService.ImpersonatorIdClaim) is not null)
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "You can't send messages while viewing as someone else.");
        var body = request.Body.Trim();
        if (body.Length == 0) return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Type a message first.");

        var uid = UserId;
        var message = new SupportMessage { ThreadUserId = uid, SenderId = uid, Body = body };
        db.SupportMessages.Add(message);

        // Tell every admin there's a new question.
        var name = User.FindFirstValue(ClaimTypes.Name) ?? "A user";
        var preview = body.Length > 80 ? body[..80] + "…" : body;
        foreach (var admin in await users.GetUsersInRoleAsync(Roles.Admin))
            if (admin.Id != uid) notifier.Send(admin.Id, $"Support chat: {name}", preview, "admin-support");

        await db.SaveChangesAsync();
        return new SupportMessageDto(message.Id, name, false, true, message.Body, message.CreatedAt);
    }

    /// <summary>Unread replies from DriveMate.</summary>
    [HttpGet("unread-count")]
    public async Task<int> Unread()
    {
        var uid = UserId;
        return await db.SupportMessages.CountAsync(m => m.ThreadUserId == uid && m.FromStaff && m.ReadAt == null);
    }
}

/// <summary>The DriveMate team's inbox: every conversation, unread first; reply as "DriveMate Support".</summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/admin/support")]
public class AdminSupportController(AppDbContext db, INotifier notifier) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<List<SupportThreadDto>> Threads()
    {
        // Small table (one row per message), so read it and group in memory: simple and works on SQLite.
        var messages = await db.SupportMessages.AsNoTracking()
            .Select(m => new { m.ThreadUserId, m.Body, m.FromStaff, m.ReadAt, m.CreatedAt, m.Id })
            .ToListAsync();
        var ids = messages.Select(m => m.ThreadUserId).Distinct().ToList();
        var people = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email, u.Role }).ToDictionaryAsync(u => u.Id);

        return messages.GroupBy(m => m.ThreadUserId)
            .Select(g =>
            {
                var last = g.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).First();
                var who = people.GetValueOrDefault(g.Key);
                return new SupportThreadDto(g.Key, who?.FullName ?? "Deleted user", who?.Email ?? "", who?.Role ?? "",
                    last.Body, last.FromStaff, last.CreatedAt, g.Count(m => !m.FromStaff && m.ReadAt == null));
            })
            .OrderByDescending(t => t.Unread > 0).ThenByDescending(t => t.LastAt)
            .ToList();
    }

    /// <summary>How many conversations have unread messages (the badge on the admin "Chats" menu link).</summary>
    [HttpGet("unread-count")]
    public async Task<int> UnreadCount() =>
        await db.SupportMessages.Where(m => !m.FromStaff && m.ReadAt == null).Select(m => m.ThreadUserId).Distinct().CountAsync();

    /// <summary>Open a conversation. Marks the user's messages as read by the team.</summary>
    [HttpGet("{userId}")]
    public async Task<ActionResult<List<SupportMessageDto>>> Open(string userId)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId)) return NotFound();
        await db.SupportMessages.Where(m => m.ThreadUserId == userId && !m.FromStaff && m.ReadAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.ReadAt, DateTime.UtcNow));
        return await SupportThreads.Messages(db, userId, staffView: true);
    }

    [HttpPost("{userId}")]
    public async Task<ActionResult<SupportMessageDto>> Reply(string userId, SupportMessageRequest request)
    {
        if (!await db.Users.AnyAsync(u => u.Id == userId)) return NotFound();
        if (userId == UserId)
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "You can't answer your own support chat.");
        var body = request.Body.Trim();
        if (body.Length == 0) return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Type a message first.");

        // Answering means the team has read everything the user sent so far.
        await db.SupportMessages.Where(m => m.ThreadUserId == userId && !m.FromStaff && m.ReadAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(m => m.ReadAt, DateTime.UtcNow));
        var message = new SupportMessage { ThreadUserId = userId, SenderId = UserId, FromStaff = true, Body = body };
        db.SupportMessages.Add(message);
        notifier.Send(userId, "DriveMate Support replied", body.Length > 80 ? body[..80] + "…" : body, "support");
        await db.SaveChangesAsync();
        return new SupportMessageDto(message.Id, SupportThreads.StaffName(User.FindFirstValue(ClaimTypes.Name)), true, true,
            message.Body, message.CreatedAt);
    }
}

internal static class SupportThreads
{
    /// <summary>How a team member is shown to users, e.g. "DriveMate Support (Ana)".</summary>
    public static string StaffName(string? fullName)
    {
        var first = (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrEmpty(first) || first == "DriveMate" ? "DriveMate Support" : $"DriveMate Support ({first})";
    }

    /// <summary>One conversation, oldest first. "Mine" = my side: the team's messages for staff, the user's for the user.</summary>
    public static async Task<List<SupportMessageDto>> Messages(AppDbContext db, string threadUserId, bool staffView)
    {
        var rows = await db.SupportMessages.AsNoTracking()
            .Where(m => m.ThreadUserId == threadUserId)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .Select(m => new { m.Id, m.Sender!.FullName, m.FromStaff, m.Body, m.CreatedAt, m.ReadAt })
            .ToListAsync();
        return rows.Select(m => new SupportMessageDto(m.Id, m.FromStaff ? StaffName(m.FullName) : m.FullName,
            m.FromStaff, m.FromStaff == staffView, m.Body, m.CreatedAt, m.FromStaff == staffView && m.ReadAt != null)).ToList();
    }
}
