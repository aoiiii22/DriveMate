using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DriveMate.Tests.Infrastructure;

namespace DriveMate.Tests;

/// <summary>The venture deck's KPI dashboard (admins only), checked against the demo data.</summary>
public class KpiTests(DriveMateFactory factory) : IClassFixture<DriveMateFactory>
{
    [Fact]
    public async Task Only_admins_see_kpis()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As(Users.Owner)).GetAsync("/api/admin/kpis")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.Anonymous().GetAsync("/api/admin/kpis")).StatusCode);
    }

    [Fact]
    public async Task Commission_is_15_percent_of_car_cost_and_10_percent_of_driver_cost()
    {
        var k = await (await factory.As(Users.Admin)).GetFromJsonAsync<JsonElement>("/api/admin/kpis");
        Assert.Equal(0.15m, k.GetProperty("commissionRate").GetDecimal());
        Assert.Equal(0.10m, k.GetProperty("driverCommissionRate").GetDecimal());
        Assert.Equal(10, k.GetProperty("availableCars").GetInt32()); // 9 demo owner cars + Leo's
        Assert.Equal(2, k.GetProperty("completedBookings").GetInt32());

        // Demo completed trips: Vios 2 days x 1,800 (self-drive) and Fortuner 3 days x 2,800 + driver 3 x 500.
        // Plus the cars' distance fees: Benguet 150 km × 2 × ₱15 × 1.2 (mountain) = 5,400; Pangasinan 110 km × 2 × ₱15 = 3,300.
        // 15% of the cars (3,600 + 5,400 + 8,400 + 3,300) + 10% of the driver (1,500) = 3,105 + 150 = 3,255.
        var money = k.GetProperty("money");
        Assert.Equal(3255m, money.GetProperty("commission").GetDecimal());
        Assert.Equal(money.GetProperty("commission").GetDecimal() + money.GetProperty("protectionFees").GetDecimal()
            - money.GetProperty("promoCost").GetDecimal(), money.GetProperty("driveMateNet").GetDecimal());
        // The split: owners + drivers + DriveMate add up to exactly what renters paid.
        Assert.True(money.GetProperty("ownerPayouts").GetDecimal() > 0);
        Assert.Equal(money.GetProperty("grossBookingValue").GetDecimal(),
            money.GetProperty("ownerPayouts").GetDecimal() + money.GetProperty("driverPayouts").GetDecimal()
            + money.GetProperty("driveMateNet").GetDecimal());

        // The seeded review answered CSAT 5 and NPS 9 (a promoter), so NPS = +100.
        Assert.Equal(100, k.GetProperty("nps").GetInt32());
        Assert.Equal(1, k.GetProperty("csatResponses").GetInt32());
        Assert.Equal(6, k.GetProperty("months").GetArrayLength());
        // The demo customer has several paid trips, so they count as a repeat customer.
        Assert.Equal(1, k.GetProperty("repeatCustomers").GetInt32());
    }
}
