using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rabbent.Api.Data;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.IntegrationTests;

/// <summary>
/// Runs the real API over HTTP on a disposable database and a temporary content root. The "Testing" environment
/// keeps user secrets (and so the real connection string) out of the process.
/// </summary>
public sealed class PaymentApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string DatabasePrefix = "Rabbent_PaymentTests_";
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"rabbent-payment-http-{Guid.NewGuid():N}");
    private string _connection = string.Empty;

    public int AdminId { get; private set; }
    public string ContentRoot => _root;

    /// <summary>Extra configuration and environment; set before the first request.</summary>
    public Dictionary<string, string> Settings { get; } = [];
    public string EnvironmentName { get; init; } = "Testing";
    public string ConnectionString => _connection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(EnvironmentName);
        builder.UseContentRoot(_root);
        builder.UseSetting("ConnectionStrings:DefaultConnection", _connection);
        builder.UseSetting("Jwt:Key", RandomSecret());
        builder.UseSetting("AdminSeed:Password", RandomSecret());
        builder.UseSetting("AdminSeed:Email", "admin@example.test");
        foreach (var (key, value) in Settings) builder.UseSetting(key, value);
    }

    public async Task InitializeAsync()
    {
        var root = Environment.GetEnvironmentVariable("RABBENT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(root))
            throw new InvalidOperationException("Set RABBENT_TEST_CONNECTION to a SQL Server instance with permission to create and drop an isolated test database.");
        _connection = new SqlConnectionStringBuilder(root) { InitialCatalog = DatabasePrefix + Guid.NewGuid().ToString("N") }.ConnectionString;
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));

        await WithDbAsync(async db =>
        {
            Assert.StartsWith(DatabasePrefix, db.Database.GetDbConnection().Database);
            AdminId = (await db.Users.SingleAsync(u => u.Role == Roles.Admin)).Id;
        });
        await SetMethodAsync(PaymentMethods.JazzCash, enabled: true);
        await SetMethodAsync(PaymentMethods.Easypaisa, enabled: true);
    }

    async Task IAsyncLifetime.DisposeAsync() => await CleanUpAsync();

    public async Task CleanUpAsync()
    {
        await using (var db = CreateDb())
        {
            if (db.Database.GetDbConnection().Database.StartsWith(DatabasePrefix, StringComparison.Ordinal))
                await db.Database.EnsureDeletedAsync();
        }
        await base.DisposeAsync();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    public async Task WithDbAsync(Func<AppDbContext, Task> work)
    {
        await using var scope = Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public AppDbContext CreateDb(params IInterceptor[] interceptors) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(_connection).AddInterceptors(interceptors).Options);

    public async Task SetMethodAsync(string method, bool enabled) =>
        (await Admin().PutAsJsonAsync("/api/payments/admin/settings", new
        {
            paymentMethod = method, isEnabled = enabled, accountHolderName = "Test Merchant", accountNumber = "TEST-ACCOUNT-NOT-REAL", instructions = "Test only"
        })).EnsureSuccessStatusCode();

    public HttpClient Admin() => ClientFor(AdminId, Roles.Admin);

    public HttpClient ClientFor(int userId, string role)
    {
        var client = CreateClient();
        using var scope = Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<IJwtTokenService>()
            .CreateToken(new User { Id = userId, FullName = $"{role} {userId}", Email = $"{userId}@example.test", Role = role }).Token;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>A new customer with one Rs 1,000 item in the cart.</summary>
    public async Task<(int Id, HttpClient Http)> CustomerAsync()
    {
        var id = 0;
        await WithDbAsync(async db =>
        {
            var unique = Guid.NewGuid().ToString("N");
            var user = new User { FullName = "Test Customer", Email = $"{unique}@example.test", PasswordHash = "unused", Role = Roles.Customer };
            var variant = new ProductVariant
            {
                Product = new Product { Name = "Test item", Price = 1000, IsActive = true, Category = new Category { Name = $"Test {unique}", IsActive = true } },
                Size = "M", Color = "Black", Sku = unique, IsActive = true, Inventory = new Inventory { Quantity = 5, LowStockThreshold = 1 }
            };
            db.AddRange(user, variant);
            await db.SaveChangesAsync();
            db.CartItems.Add(new CartItem { UserId = user.Id, ProductVariantId = variant.Id, Quantity = 1 });
            await db.SaveChangesAsync();
            id = user.Id;
        });
        return (id, ClientFor(id, Roles.Customer));
    }

    public static object Checkout(string method, string? reference = null, decimal? expectedTotal = null) => new
    {
        fullName = "Test Customer", phone = "555-0100", addressLine1 = "1 Test Street", city = "Lahore", country = "Pakistan",
        paymentMethod = method, paymentReference = reference,
        paymentTransferredAt = reference is null ? (DateTime?)null : new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc), expectedTotal
    };

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response, int expected = 200)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == expected, $"Expected {expected}, got {(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    public static async Task<int> PlaceAsync(HttpClient http, string method, string? reference = null) =>
        (await JsonAsync(await http.PostAsJsonAsync("/api/orders/checkout", Checkout(method, reference)), 201)).GetProperty("id").GetInt32();

    public static Task<HttpResponseMessage> UploadAsync(HttpClient http, int orderId, byte[] bytes, string name = "receipt.png", string type = "image/png", string? reference = null)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(type);
        var form = new MultipartFormDataContent { { file, "receipt", name } };
        if (reference is not null) form.Add(new StringContent(reference), "paymentReference");
        return http.PostAsync($"/api/orders/{orderId}/payment-receipt", form);
    }

    public Task<HttpResponseMessage> ReviewAsync(int orderId, bool approve) =>
        Admin().PostAsJsonAsync($"/api/orders/admin/{orderId}/{(approve ? "verify" : "reject")}-payment", new { reason = "Amount does not match", notes = "checked" });

    private static string RandomSecret() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
}

internal static class TestReceipts
{
    private static readonly byte[] PngHeader =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R'];

    /// <summary>PNG header followed by a marker byte, so two receipts can be told apart.</summary>
    public static byte[] Png(byte marker = 1, int size = 64)
    {
        var bytes = new byte[size];
        PngHeader.CopyTo(bytes, 0);
        bytes[^1] = marker;
        return bytes;
    }
}
