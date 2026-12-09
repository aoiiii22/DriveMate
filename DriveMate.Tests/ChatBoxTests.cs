using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>The chat box: one list of conversations with unread numbers and "Seen", like a shop app's chat.</summary>
public class ChatBoxTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private async Task<int> NewBooking(int daysAhead)
    {
        var mark = await factory.As(Users.Customer);
        var start = DateTime.Today.AddDays(daysAhead).AddHours(8);
        var res = await mark.PostAsJsonAsync("/api/bookings", new
        {
            vehicleId = 1, withDriver = false, start, end = start.AddDays(1),
            acceptAgreement = true, acceptTerms = true, handover = "OwnerLocation",
            pickupPlaceId = "nueva-ecija/san-jose-city", destinationPlaceId = "benguet",
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> Chat(HttpClient client, int bookingId)
    {
        var list = await client.GetFromJsonAsync<JsonElement>("/api/chats");
        return list.EnumerateArray().Single(c => c.GetProperty("key").GetString() == $"booking-{bookingId}");
    }

    [Fact]
    public async Task A_message_is_unread_for_the_owner_until_they_open_it_then_the_customer_sees_Seen()
    {
        var id = await NewBooking(700);
        var mark = await factory.As(Users.Customer);
        var maria = await factory.As(Users.Owner);

        // A new booking already has a chat, even before anyone writes.
        var empty = await Chat(maria, id);
        Assert.Equal(0, empty.GetProperty("unread").GetInt32());
        Assert.Contains("Jhodel", empty.GetProperty("title").GetString()); // named after the customer

        Assert.Equal(HttpStatusCode.OK, (await mark.PostAsJsonAsync($"/api/bookings/{id}/messages", new { body = "Is there a child seat?" })).StatusCode);

        var forOwner = await Chat(maria, id);
        Assert.Equal(1, forOwner.GetProperty("unread").GetInt32());
        Assert.Equal("Is there a child seat?", forOwner.GetProperty("lastMessage").GetString());
        Assert.True(await maria.GetFromJsonAsync<int>("/api/chats/unread-count") >= 1);

        // Not read yet: no "Seen" for Mark.
        var before = await mark.GetFromJsonAsync<JsonElement>($"/api/bookings/{id}/messages");
        Assert.False(before[0].GetProperty("seen").GetBoolean());
        Assert.False((await Chat(mark, id)).GetProperty("lastSeen").GetBoolean());

        // Maria opens the chat: it's read for her, and Mark's message shows "Seen".
        await maria.GetFromJsonAsync<JsonElement>($"/api/bookings/{id}/messages");
        Assert.Equal(0, (await Chat(maria, id)).GetProperty("unread").GetInt32());
        var after = await mark.GetFromJsonAsync<JsonElement>($"/api/bookings/{id}/messages");
        Assert.True(after[0].GetProperty("seen").GetBoolean());
        Assert.True((await Chat(mark, id)).GetProperty("lastSeen").GetBoolean());
    }

    [Fact]
    public async Task Customers_have_a_DriveMate_Support_chat_first_but_admins_answer_from_their_Chats_tab()
    {
        var bea = await factory.As(Users.OtherCustomer);
        var mine = await bea.GetFromJsonAsync<JsonElement>("/api/chats");
        Assert.Equal("support", mine[0].GetProperty("key").GetString());

        var admin = await factory.As(Users.Admin);
        var staff = await admin.GetFromJsonAsync<JsonElement>("/api/chats");
        Assert.DoesNotContain(staff.EnumerateArray(), c => c.GetProperty("key").GetString() == "support");
    }

    [Fact]
    public async Task Nobody_sees_or_opens_a_chat_for_a_booking_they_are_not_part_of()
    {
        var id = await NewBooking(710);
        var bea = await factory.As(Users.OtherCustomer);
        var list = await bea.GetFromJsonAsync<JsonElement>("/api/chats");
        Assert.DoesNotContain(list.EnumerateArray(), c => c.GetProperty("key").GetString() == $"booking-{id}");
        Assert.Equal(HttpStatusCode.NotFound, (await bea.GetAsync($"/api/bookings/{id}/messages")).StatusCode);
    }

    [Fact]
    public async Task A_new_message_notification_opens_the_chat_box()
    {
        var id = await NewBooking(720);
        var mark = await factory.As(Users.Customer);
        await mark.PostAsJsonAsync($"/api/bookings/{id}/messages", new { body = "See you at 8!" });

        var maria = await factory.As(Users.Owner);
        var notes = await maria.GetFromJsonAsync<JsonElement>("/api/notifications");
        var note = notes.EnumerateArray().First(n => n.GetProperty("title").GetString()!.StartsWith("Message from")
            && n.GetProperty("bookingId").GetInt32() == id);
        Assert.Equal("chat", note.GetProperty("page").GetString());
    }
}
