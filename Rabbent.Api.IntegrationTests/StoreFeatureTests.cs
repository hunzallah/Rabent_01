using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Rabbent.Api.Data;
using Rabbent.Api.Models;
using static Rabbent.Api.IntegrationTests.PaymentApiFactory;

namespace Rabbent.Api.IntegrationTests;

/// <summary>Delivery areas, map coordinates, public store settings and production safeguards.</summary>
public sealed class StoreFeatureTests(PaymentApiFactory api) : IClassFixture<PaymentApiFactory>
{
    [Theory]
    [InlineData("COD")]
    [InlineData("JazzCash")]
    [InlineData("Easypaisa")]
    public async Task DeliveryChargeAndCoupon_GiveOneTotal_FromQuoteToConfirmation(string method)
    {
        var city = NewCity();
        var area = await NewAreaAsync(city, "Centre", 175.50m);
        var (_, customer) = await api.CustomerAsync();

        var quote = await JsonAsync(await customer.PostAsJsonAsync("/api/orders/quote", new { city, deliveryLocationId = area, couponCode = await NewCouponAsync(100) }));
        Assert.Equal(1000m, quote.GetProperty("subtotal").GetDecimal());
        Assert.Equal(175.50m, quote.GetProperty("deliveryFee").GetDecimal());
        Assert.Equal(1000m - 100m + 175.50m, quote.GetProperty("totalAmount").GetDecimal());

        // The extra amounts stand for a tampered browser request; the API has no such input.
        var reference = method == "COD" ? null : $"Z-{Guid.NewGuid():N}";
        var order = await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", new
        {
            fullName = "Test Customer", phone = "555-0100", addressLine1 = "1 Test Street", city, deliveryLocationId = area,
            couponCode = await NewCouponAsync(100), paymentMethod = method, paymentReference = reference,
            paymentTransferredAt = reference is null ? (DateTime?)null : DateTime.UtcNow.AddMinutes(-5),
            expectedTotal = quote.GetProperty("totalAmount").GetDecimal(), deliveryFee = 0, totalAmount = 1, subtotal = 1, discountAmount = 999
        }), 201);
        var saved = await JsonAsync(await customer.GetAsync($"/api/orders/{order.GetProperty("id").GetInt32()}"));
        foreach (var name in new[] { "subtotal", "deliveryFee", "discountAmount", "totalAmount" })
            Assert.Equal(quote.GetProperty(name).GetDecimal(), saved.GetProperty(name).GetDecimal());
        Assert.Equal("Centre", saved.GetProperty("deliveryLocationName").GetString());
    }

    [Fact]
    public async Task InvalidDeliveryAreas_AreRefused()
    {
        var city = NewCity();
        var active = await NewAreaAsync(city, "North", 100);
        var inactive = await NewAreaAsync(city, "South", 5, isActive: false);
        var elsewhere = await NewAreaAsync(NewCity(), "Other", 5);
        var (_, customer) = await api.CustomerAsync();

        foreach (var area in new[] { inactive, elsewhere, 999_999 })
        {
            await JsonAsync(await customer.PostAsJsonAsync("/api/orders/quote", new { city, deliveryLocationId = area }), 400);
            await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Order(city, area)), 400);
        }
        await JsonAsync(await customer.PostAsJsonAsync("/api/orders/quote", new { city = NewCity() }), 400);
        Assert.Equal(100, (await JsonAsync(await customer.PostAsJsonAsync("/api/orders/quote", new { city }))).GetProperty("deliveryFee").GetDecimal());

        // With two areas in one city the customer has to choose; the API does not guess a price.
        var second = await NewAreaAsync(city, "West", 300);
        var refused = await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Order(city, null)), 400);
        Assert.Contains("Choose your delivery area", refused.GetProperty("message").GetString());
        Assert.Equal(300, (await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Order(city, second)), 201)).GetProperty("deliveryFee").GetDecimal());
        Assert.NotEqual(active, second);
    }

    [Fact]
    public async Task DeliveryAreas_AreManagedByAdminsOnly_AndOrdersKeepTheirAreaAndCharge()
    {
        var city = NewCity();
        var (_, customer) = await api.CustomerAsync();
        var body = new { name = "Centre", city, deliveryFee = 80, estimatedDeliveryDays = 2, isActive = true };
        await JsonAsync(await api.CreateClient().PostAsJsonAsync("/api/delivery-locations", body), 401);
        await JsonAsync(await customer.PostAsJsonAsync("/api/delivery-locations", body), 403);
        var area = await NewAreaAsync(city, "Centre", 80);
        await JsonAsync(await customer.PutAsJsonAsync($"/api/delivery-locations/{area}", body), 403);
        await JsonAsync(await customer.DeleteAsync($"/api/delivery-locations/{area}"), 403);
        await JsonAsync(await api.Admin().PostAsJsonAsync("/api/delivery-locations", body), 409);
        await JsonAsync(await api.Admin().PostAsJsonAsync("/api/delivery-locations", new { name = "X", city, deliveryFee = -1 }), 400);

        var orderId = (await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Order(city, area)), 201)).GetProperty("id").GetInt32();
        await JsonAsync(await api.Admin().PutAsJsonAsync($"/api/delivery-locations/{area}", new { name = "Renamed", city, deliveryFee = 500, estimatedDeliveryDays = 2, isActive = false }));
        Assert.DoesNotContain(city, await customer.GetStringAsync("/api/delivery-locations?includeInactive=true"));
        Assert.Contains(city, await api.Admin().GetStringAsync("/api/delivery-locations?includeInactive=true"));
        await JsonAsync(await api.Admin().DeleteAsync($"/api/delivery-locations/{area}"), 204);

        var order = await JsonAsync(await customer.GetAsync($"/api/orders/{orderId}"));
        Assert.Equal("Centre", order.GetProperty("deliveryLocationName").GetString());
        Assert.Equal(80, order.GetProperty("deliveryFee").GetDecimal());
        Assert.Equal(1080, order.GetProperty("totalAmount").GetDecimal());
    }

    [Fact]
    public async Task MapCoordinates_AreSavedWithTheOrderAndAddress_AndValidated()
    {
        var city = NewCity();
        await NewAreaAsync(city, "Centre", 10);
        var (_, customer) = await api.CustomerAsync();
        object Pin(double? latitude, double? longitude) => new
        {
            fullName = "Test Customer", phone = "555-0100", addressLine1 = "1 Test Street", city, paymentMethod = "COD", saveAddress = true, latitude, longitude
        };
        foreach (var (latitude, longitude) in new (double?, double?)[] { (91, 10), (10, 181), (31.5, null), (null, 74.3) })
            await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Pin(latitude, longitude)), 400);

        var order = await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Pin(31.520370, 74.358749)), 201);
        var address = (await JsonAsync(await customer.GetAsync("/api/addresses")))[0];
        foreach (var saved in new[] { order, address })
        {
            Assert.Equal(31.520370, saved.GetProperty("latitude").GetDouble(), 6);
            Assert.Equal(74.358749, saved.GetProperty("longitude").GetDouble(), 6);
        }
    }

    [Fact]
    public async Task StoreSettings_HideUnconfiguredFeatures()
    {
        var settings = await JsonAsync(await api.CreateClient().GetAsync("/api/store/settings"));
        Assert.False(settings.GetProperty("whatsApp").GetProperty("isEnabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, settings.GetProperty("whatsApp").GetProperty("number").ValueKind);
        Assert.False(settings.GetProperty("map").GetProperty("isEnabled").GetBoolean());

        await JsonAsync(await api.CreateClient().GetAsync("/api/store/geocode/reverse?latitude=31&longitude=74"), 401);
        var (_, customer) = await api.CustomerAsync();
        await JsonAsync(await customer.GetAsync("/api/store/geocode/reverse?latitude=31&longitude=74"), 503);
        await JsonAsync(await customer.GetAsync("/api/store/geocode/reverse?latitude=99&longitude=74"), 400);
        await JsonAsync(await customer.GetAsync("/api/store/geocode/search?text=a"), 400);
    }

    [Fact]
    public async Task DisabledAndDemotedAccounts_LoseAccessImmediately()
    {
        var (id, customer) = await api.CustomerAsync();
        await JsonAsync(await customer.GetAsync("/api/cart"));
        await api.WithDbAsync(db => db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(u => u.SetProperty(x => x.IsActive, false)));
        await JsonAsync(await customer.GetAsync("/api/cart"), 401);

        var (second, _) = await api.CustomerAsync();
        await JsonAsync(await api.ClientFor(second, Roles.Admin).GetAsync("/api/admin/dashboard"), 401);
    }

    [Fact]
    public async Task AdminVariantList_ReturnsVariants()
    {
        var (_, customer) = await api.CustomerAsync();
        var sku = (await JsonAsync(await customer.GetAsync("/api/cart"))).GetProperty("items")[0].GetProperty("sku").GetString();
        await JsonAsync(await customer.GetAsync("/api/variants"), 403);
        var list = await JsonAsync(await api.Admin().GetAsync($"/api/variants?search={sku}"));
        Assert.Equal("Test item", list.GetProperty("items")[0].GetProperty("productName").GetString());
    }

    [Fact]
    public async Task CouponGuessing_IsRateLimited()
    {
        var (_, customer) = await api.CustomerAsync();
        var last = 200;
        for (var i = 0; i < 21; i++)
            last = (int)(await customer.PostAsJsonAsync("/api/coupons/validate", new { code = $"GUESS{i}", orderAmount = 1000 })).StatusCode;
        Assert.Equal(429, last);
    }

    [Fact]
    public async Task Production_HidesSwagger_SkipsSampleData_AndPublishesOnlyPublicSettings()
    {
        var live = new PaymentApiFactory { EnvironmentName = "Production" };
        live.Settings["WhatsApp:SupportNumber"] = "+00 not real"; // An invalid value must stay hidden.
        live.Settings["Map:TileUrl"] = "https://tiles.example.test/{z}/{x}/{y}.png?apiKey={apiKey}";
        live.Settings["Map:TileApiKey"] = "browser-tile-key";
        live.Settings["Map:GeocodingApiKey"] = "server-only-key";
        await live.InitializeAsync();
        try
        {
            var client = live.CreateClient();
            Assert.Equal(404, (int)(await client.GetAsync("/swagger/v1/swagger.json")).StatusCode);
            Assert.Equal(404, (int)(await client.GetAsync("/swagger/index.html")).StatusCode);
            var response = await client.GetAsync("/api/store/settings");
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("browser-tile-key", body);
            Assert.DoesNotContain("server-only-key", body);
            Assert.Contains("\"whatsApp\":{\"isEnabled\":false", body);
            Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
            await live.WithDbAsync(async db =>
            {
                Assert.False(await db.Products.AnyAsync());
                Assert.False(await db.Coupons.AnyAsync());
                Assert.False(await db.DeliveryLocations.AnyAsync());
            });

            // Without a delivery area there is no charge to apply, so nothing can be ordered for free by accident.
            var (_, customer) = await live.CustomerAsync();
            await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Checkout("COD")), 400);
        }
        finally { await live.CleanUpAsync(); }
    }

    [Fact]
    public async Task AnExistingDatabase_IsNotMigratedWithoutPermission()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("RABBENT_TEST_CONNECTION")) { InitialCatalog = $"Rabbent_PaymentTests_{Guid.NewGuid():N}" }.ConnectionString;
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options);
        var migrations = db.Database.GetMigrations().ToList();
        try
        {
            await db.GetService<IMigrator>().MigrateAsync(migrations[0]);

            var refused = new PaymentApiFactory();
            Directory.CreateDirectory(Path.Combine(refused.ContentRoot, "wwwroot"));
            refused.Settings["ConnectionStrings:DefaultConnection"] = connection;
            var error = Assert.ThrowsAny<Exception>(() => refused.CreateClient());
            Assert.Contains("Nothing was changed", error.ToString());
            Assert.Equal([migrations[0]], await db.Database.GetAppliedMigrationsAsync());

            var allowed = new PaymentApiFactory();
            Directory.CreateDirectory(Path.Combine(allowed.ContentRoot, "wwwroot"));
            allowed.Settings["ConnectionStrings:DefaultConnection"] = connection;
            allowed.Settings["Database:MigrateOnStartup"] = "true";
            allowed.CreateClient();
            Assert.Equal(migrations, await db.Database.GetAppliedMigrationsAsync());
            allowed.Dispose();
        }
        finally
        {
            Assert.StartsWith("Rabbent_PaymentTests_", db.Database.GetDbConnection().Database);
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static string NewCity() => $"City {Guid.NewGuid():N}";

    private static object Order(string city, int? area) => new
    {
        fullName = "Test Customer", phone = "555-0100", addressLine1 = "1 Test Street", city, deliveryLocationId = area, paymentMethod = "COD"
    };

    private async Task<int> NewAreaAsync(string city, string name, decimal fee, bool isActive = true) =>
        (await JsonAsync(await api.Admin().PostAsJsonAsync("/api/delivery-locations", new { name, city, deliveryFee = fee, estimatedDeliveryDays = 2, isActive }), 201)).GetProperty("id").GetInt32();

    private async Task<string> NewCouponAsync(decimal amount)
    {
        var code = $"T{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        await JsonAsync(await api.Admin().PostAsJsonAsync("/api/coupons", new { code, discountType = "Fixed", discountValue = amount, minOrderAmount = 0, startsAt = DateTime.UtcNow.AddDays(-1), expiresAt = DateTime.UtcNow.AddDays(1), isActive = true }), 201);
        return code;
    }
}
