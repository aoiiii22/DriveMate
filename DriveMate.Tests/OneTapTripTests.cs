using System.Net;
using System.Net.Http.Json;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DriveMate.Tests;

/// <summary>One-tap Start trip / Return vehicle: no photos, odometer or fuel, just the status change.</summary>
public class OneTapTripTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    /// <summary>A confirmed, unpaid booking for Bea on Maria's Vios that starts today.</summary>
    private async Task<int> ConfirmedBookingStartingToday()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bea = await db.Users.SingleAsync(u => u.Email == Users.OtherCustomer);
        var booking = new Booking
        {
            CustomerId = bea.Id, VehicleId = 1, Status = BookingStatus.Confirmed,
            StartDate = DateTime.Now, EndDate = DateTime.Now.AddDays(1), // now: a start 6h ago would be a no-show
            PickupLocation = "San Jose City", Destination = "Baguio",
            TotalPrice = 2500, SecurityDeposit = 3000, DepositStatus = DepositStatus.Unpaid,
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        return booking.Id;
    }

    private async Task<Booking> Load(int id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Bookings.AsNoTracking().Include(b => b.Inspections).SingleAsync(b => b.Id == id);
    }

    [Fact]
    public async Task Start_and_return_change_the_status_without_photos()
    {
        var id = await ConfirmedBookingStartingToday();
        var maria = await factory.As(Users.Owner);

        // Can't return a trip that hasn't started.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsync($"/api/bookings/{id}/trip/Return", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/bookings/{id}/trip/PickUp", null)).StatusCode);
        var started = await Load(id);
        Assert.Equal(BookingStatus.Ongoing, started.Status);
        Assert.True(started.IsPaid);                         // cash handed over at pick-up
        Assert.Equal(DepositStatus.Held, started.DepositStatus);

        // Starting twice is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsync($"/api/bookings/{id}/trip/PickUp", null)).StatusCode);

        // The owner confirms the return.
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/bookings/{id}/trip/Return", null)).StatusCode);
        var done = await Load(id);
        Assert.Equal(BookingStatus.Completed, done.Status);
        Assert.Empty(done.Inspections);                      // nothing saved about photos
    }

    [Fact]
    public async Task Outsiders_cannot_start_someone_elses_trip()
    {
        var id = await ConfirmedBookingStartingToday();
        foreach (var outsider in new[] { Users.Customer, Users.OtherOwner, Users.Driver })
        {
            var client = await factory.As(outsider);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/bookings/{id}/trip/PickUp", null)).StatusCode);
        }
        Assert.Equal(BookingStatus.Confirmed, (await Load(id)).Status);
    }

    [Fact]
    public async Task Trips_cannot_start_before_pick_up_day()
    {
        var id = await ConfirmedBookingStartingToday();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var b = await db.Bookings.SingleAsync(x => x.Id == id);
            b.StartDate = DateTime.Today.AddDays(3);
            b.EndDate = DateTime.Today.AddDays(4);
            await db.SaveChangesAsync();
        }
        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsync($"/api/bookings/{id}/trip/PickUp", null)).StatusCode);
    }

    [Fact]
    public async Task The_customer_cannot_confirm_hand_over_or_return_themselves()
    {
        // Otherwise a customer could mark a cash booking as paid, or "return" a car they still have.
        var id = await ConfirmedBookingStartingToday();
        var bea = await factory.As(Users.OtherCustomer);
        Assert.Equal(HttpStatusCode.Forbidden, (await bea.PostAsync($"/api/bookings/{id}/trip/PickUp", null)).StatusCode);
        var still = await Load(id);
        Assert.Equal(BookingStatus.Confirmed, still.Status);
        Assert.False(still.IsPaid);

        var maria = await factory.As(Users.Owner);
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsync($"/api/bookings/{id}/trip/PickUp", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await bea.PostAsync($"/api/bookings/{id}/trip/Return", null)).StatusCode);
        Assert.Equal(BookingStatus.Ongoing, (await Load(id)).Status);
    }
}
