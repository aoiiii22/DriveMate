using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>In-app support chat with DriveMate (venture deck: customer service through in-app support chat).</summary>
public class SupportTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public async Task User_and_admin_can_chat_and_others_cannot_read_it()
    {
        var customer = await factory.As(Users.Customer);
        var sent = await customer.PostAsJsonAsync("/api/support", new { body = "How do I change my pick-up time?" });
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.PostAsJsonAsync("/api/support", new { body = "   " })).StatusCode);

        // The admin sees the thread as unread, opens it and replies.
        var admin = await factory.As(Users.Admin);
        var threads = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/support")).EnumerateArray().ToList();
        var thread = threads.Single(t => t.GetProperty("email").GetString() == Users.Customer);
        Assert.Equal(1, thread.GetProperty("unread").GetInt32());
        var userId = thread.GetProperty("userId").GetString();
        await admin.GetFromJsonAsync<JsonElement>($"/api/admin/support/{userId}");
        Assert.Equal(HttpStatusCode.OK,
            (await admin.PostAsJsonAsync($"/api/admin/support/{userId}", new { body = "Message the owner from My trips." })).StatusCode);

        // The admin got a notification; the customer sees the reply from "DriveMate Support".
        Assert.Contains("Support chat", (await admin.GetStringAsync("/api/notifications")));
        Assert.Equal(1, await customer.GetFromJsonAsync<int>("/api/support/unread-count"));
        var mine = (await customer.GetFromJsonAsync<JsonElement>("/api/support")).EnumerateArray().ToList();
        Assert.Equal(2, mine.Count);
        Assert.True(mine[0].GetProperty("mine").GetBoolean());
        Assert.StartsWith("DriveMate Support", mine[1].GetProperty("senderName").GetString());
        Assert.Equal(0, await customer.GetFromJsonAsync<int>("/api/support/unread-count"));

        // Someone else only sees their own (empty) conversation and can't use the admin inbox.
        var other = await factory.As(Users.OtherCustomer);
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>("/api/support")).EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/admin/support")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/admin/support/{userId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Anonymous().GetAsync("/api/support")).StatusCode);
    }
}
