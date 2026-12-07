using System.Net;
using System.Net.Http.Json;
using DriveMate.Server.Data;
using DriveMate.Server.Models;
using DriveMate.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DriveMate.Tests;

/// <summary>Trips with a driver need an admin-approved account, the same as self-drive.</summary>
public class BookingVerificationTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    private const int Vios = 1;
    private const int Paolo = 1; // driver id

    private static object WithDriver(int dayOffset) => new
    {
        vehicleId = Vios,
        withDriver = true,
        driverId = Paolo,
        start = DateTime.Today.AddDays(dayOffset).AddHours(8),
        end = DateTime.Today.AddDays(dayOffset + 1).AddHours(18),
        acceptAgreement = true, acceptTerms = true,
        handover = "OwnerLocation",
        pickupPlaceId = "nueva-ecija/san-jose-city",
        destinationPlaceId = "benguet",
    };

    private async Task SetBeaVerification(VerificationStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var bea = await db.Users.SingleAsync(u => u.Email == Users.OtherCustomer);
        var v = await db.UserVerifications.FirstOrDefaultAsync(x => x.UserId == bea.Id);
        if (v is null)
        {
            v = new UserVerification { UserId = bea.Id, LicenseNumber = "N01-23-456789", LicenseExpiry = DateTime.Today.AddYears(2) };
            db.UserVerifications.Add(v);
        }
        v.Status = status;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Driver_trips_need_an_approved_account()
    {
        var bea = await factory.As(Users.OtherCustomer);

        // Nothing sent yet: blocked.
        Assert.Equal(HttpStatusCode.Forbidden, (await bea.PostAsJsonAsync("/api/bookings", WithDriver(300))).StatusCode);

        // Sent but not checked yet: still blocked (this used to be allowed).
        await SetBeaVerification(VerificationStatus.Pending);
        Assert.Equal(HttpStatusCode.Forbidden, (await bea.PostAsJsonAsync("/api/bookings", WithDriver(300))).StatusCode);

        // Rejected: blocked.
        await SetBeaVerification(VerificationStatus.Rejected);
        Assert.Equal(HttpStatusCode.Forbidden, (await bea.PostAsJsonAsync("/api/bookings", WithDriver(300))).StatusCode);

        // Approved by an admin: the booking goes through.
        await SetBeaVerification(VerificationStatus.Approved);
        Assert.Equal(HttpStatusCode.Created, (await bea.PostAsJsonAsync("/api/bookings", WithDriver(300))).StatusCode);
    }
}
