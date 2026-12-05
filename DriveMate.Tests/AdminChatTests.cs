using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>Admins can read (not write) booking chats, and each opened chat is saved in the activity log.</summary>
public class AdminChatTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public async Task Admin_can_read_booking_chats_and_each_view_is_logged_once()
    {
        var customer = await factory.As(Users.Customer);
        var bookings = await customer.GetFromJsonAsync<List<JsonElement>>("/api/bookings/mine");
        var id = bookings!.First().GetProperty("id").GetInt32();
        (await customer.PostAsJsonAsync($"/api/bookings/{id}/messages", new { body = "Can I return the car at 7 PM?" })).EnsureSuccessStatusCode();

        // The chat shows in the admin list and can be found by booking number.
        var admin = await factory.As(Users.Admin);
        var list = (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/booking-chats?search=%23{id}")).EnumerateArray().ToList();
        var chat = Assert.Single(list);
        Assert.Equal("Can I return the car at 7 PM?", chat.GetProperty("lastMessage").GetString());
        Assert.Equal("Mark Natividad", chat.GetProperty("customerName").GetString());

        // Opening it twice (the page refreshes) shows the messages but logs only one entry.
        for (var i = 0; i < 2; i++)
        {
            var messages = (await admin.GetFromJsonAsync<JsonElement>($"/api/admin/booking-chats/{id}")).EnumerateArray().ToList();
            Assert.Contains(messages, m => m.GetProperty("senderRole").GetString() == "Customer" && !m.GetProperty("mine").GetBoolean());
        }
        var audit = (await (await factory.As(Users.SuperAdmin)).GetFromJsonAsync<JsonElement>("/api/superadmin/audit?action=BookingChatViewed"))
            .EnumerateArray().Where(a => a.GetProperty("details").GetString()!.StartsWith($"Booking #{id} ")).ToList();
        Assert.Single(audit);

        // Admins only read: there is no way to post here. Customers, owners and drivers can't open the admin view.
        Assert.Equal(HttpStatusCode.MethodNotAllowed,
            (await admin.PostAsJsonAsync($"/api/admin/booking-chats/{id}", new { body = "hi" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/admin/booking-chats/999999")).StatusCode);
        foreach (var who in new[] { Users.Customer, Users.Owner, Users.Driver })
        {
            var client = await factory.As(who);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/booking-chats")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/admin/booking-chats/{id}")).StatusCode);
        }
    }

    [Fact]
    public async Task Admin_menu_badge_counts_unread_support_conversations()
    {
        var admin = await factory.As(Users.Admin);
        var before = await admin.GetFromJsonAsync<int>("/api/admin/support/unread-count");
        (await (await factory.As(Users.OtherCustomer)).PostAsJsonAsync("/api/support", new { body = "Hello?" })).EnsureSuccessStatusCode();
        (await (await factory.As(Users.OtherCustomer)).PostAsJsonAsync("/api/support", new { body = "Anyone there?" })).EnsureSuccessStatusCode();
        Assert.Equal(before + 1, await admin.GetFromJsonAsync<int>("/api/admin/support/unread-count")); // one person = one conversation
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As(Users.Customer)).GetAsync("/api/admin/support/unread-count")).StatusCode);
    }
}
