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
    public async Task Commission_is_15_percent_of_completed_car_and_driver_cost()
    {
        var k = await (await factory.As(Users.Admin)).GetFromJsonAsync<JsonElement>("/api/admin/kpis");
        Assert.Equal(0.15m, k.GetProperty("commissionRate").GetDecimal());
        Assert.Equal(9, k.GetProperty("availableCars").GetInt32());
        Assert.Equal(2, k.GetProperty("completedBookings").GetInt32());

        // Demo completed trips: Vios 2 days x 1,800 (self-drive) and Fortuner 3 days x 2,800 + driver 3 x 500.
        // 15% of (3,600 + 8,400 + 1,500) = 2,025.
        var money = k.GetProperty("money");
        Assert.Equal(2025m, money.GetProperty("commission").GetDecimal());
        Assert.Equal(money.GetProperty("commission").GetDecimal() + money.GetProperty("protectionFees").GetDecimal()
            - money.GetProperty("promoCost").GetDecimal(), money.GetProperty("driveMateNet").GetDecimal());

        // The seeded review answered CSAT 5 and NPS 9 (a promoter), so NPS = +100.
        Assert.Equal(100, k.GetProperty("nps").GetInt32());
        Assert.Equal(1, k.GetProperty("csatResponses").GetInt32());
        Assert.Equal(6, k.GetProperty("months").GetArrayLength());
        // The demo customer has several paid trips, so they count as a repeat customer.
        Assert.Equal(1, k.GetProperty("repeatCustomers").GetInt32());
    }
}
