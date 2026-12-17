using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Rabbent.Api.Controllers;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.AspNetCore.Hosting;

namespace Rabbent.Api.IntegrationTests;

public sealed class SqlServerWorkflowTests
{
    [Fact]
    public async Task RegistrationCheckoutCouponOrderCancellationAndOwnership_WorkAgainstSqlServer()
    {
        var rootConnection = Environment.GetEnvironmentVariable("RABBENT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(rootConnection))
            throw new InvalidOperationException("Set RABBENT_TEST_CONNECTION to a SQL Server instance with permission to create and drop an isolated test database.");

        var connectionBuilder = new SqlConnectionStringBuilder(rootConnection)
        {
            InitialCatalog = $"Rabbent_AgentTests_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connectionBuilder.ConnectionString).Options;
        await using var db = new AppDbContext(options);

        try
        {
            await db.Database.MigrateAsync();

            var hasher = new PasswordHasherService();
            var signingKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48));
            var jwt = new JwtTokenService(Options.Create(new JwtOptions { Key = signingKey, Issuer = "integration-test", Audience = "test-client", ExpiryMinutes = 20 }));
            var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
            var currentUser = new CurrentUserService(accessor);
            var auth = new AuthController(db, hasher, jwt, currentUser);
            var email = $"customer-{Guid.NewGuid():N}@example.test";

            var registration = await auth.Register(new RegisterRequest { FullName = "Test Customer", Email = email, Password = "Correct horse battery staple", Phone = "555-0100" });
            Assert.Equal(201, Assert.IsType<ObjectResult>(registration).StatusCode);
            Assert.IsType<OkObjectResult>(await auth.Login(new LoginRequest { Email = email, Password = "Correct horse battery staple" }));
            await Assert.ThrowsAsync<ApiException>(() => auth.Login(new LoginRequest { Email = email, Password = "not the password" }));
            var customer = await db.Users.SingleAsync(user => user.Email == email);
            Assert.Equal(Roles.Customer, customer.Role);
            Assert.True(hasher.Verify("Correct horse battery staple", customer.PasswordHash));

            var otherCustomer = new User { FullName = "Other Customer", Email = $"other-{Guid.NewGuid():N}@example.test", PasswordHash = hasher.Hash("test password"), Role = Roles.Customer };
            var category = new Category { Name = $"Integration {Guid.NewGuid():N}", IsActive = true };
            var product = new Product { Name = "Integration product", Category = category, Price = 100, IsActive = true };
            var variant = new ProductVariant
            {
                Product = product, Size = "M", Color = "Black", Sku = $"TEST-{Guid.NewGuid():N}", IsActive = true,
                Inventory = new Inventory { Quantity = 5, LowStockThreshold = 1 }
            };
            var coupon = new Coupon
            {
                Code = $"TEST{Guid.NewGuid():N}"[..20].ToUpperInvariant(), IsActive = true, DiscountType = DiscountType.Fixed,
                DiscountValue = 20, MinOrderAmount = 0, StartsAt = DateTime.UtcNow.AddMinutes(-1), ExpiresAt = DateTime.UtcNow.AddDays(1), UsageLimit = 1
            };
            db.Users.Add(otherCustomer);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.ProductVariants.Add(variant);
            db.Coupons.Add(coupon);
            db.DeliveryLocations.Add(TestStorage.FreeArea("Lahore"));
            await db.SaveChangesAsync();

            var httpContext = accessor.HttpContext!;
            var addresses = new AddressesController(db, currentUser) { ControllerContext = new ControllerContext { HttpContext = httpContext } };
            httpContext.User = Principal(customer.Id, Roles.Customer);
            var addressRequest = new AddressRequest
            {
                FullName = "Test Customer", Phone = "555-0100", AddressLine1 = "1 Test Street", City = "Lahore", Country = "Pakistan", IsDefault = true
            };
            var addressResponse = Assert.IsType<ObjectResult>(await addresses.Create(addressRequest));
            var address = Assert.IsType<AddressDto>(addressResponse.Value);
            Assert.Equal(201, addressResponse.StatusCode);
            Assert.IsType<OkObjectResult>(await addresses.GetById(address.Id));
            httpContext.User = Principal(otherCustomer.Id, Roles.Customer);
            await Assert.ThrowsAsync<ApiException>(() => addresses.GetById(address.Id));
            await Assert.ThrowsAsync<ApiException>(() => addresses.Update(address.Id, addressRequest));

            httpContext.User = Principal(otherCustomer.Id, Roles.Admin);
            var adminAddresses = new AddressesController(db, currentUser) { ControllerContext = new ControllerContext { HttpContext = httpContext } };
            var adminAddressRequest = new AdminAddressRequest
            {
                UserId = otherCustomer.Id, FullName = "Other Customer", Phone = "555-0101", AddressLine1 = "2 Test Street",
                City = "Karachi", Country = "Pakistan", IsDefault = true
            };
            var adminAddressResponse = Assert.IsType<ObjectResult>(await adminAddresses.AdminCreate(adminAddressRequest));
            var adminAddress = Assert.IsType<AdminAddressDto>(adminAddressResponse.Value);
            Assert.Equal(otherCustomer.Id, adminAddress.UserId);
            Assert.IsType<OkObjectResult>(await adminAddresses.AdminUpdate(adminAddress.Id, adminAddressRequest));
            Assert.IsType<NoContentResult>(await adminAddresses.AdminDelete(adminAddress.Id));

            var cart = new CartService(db);
            var cartSummary = await cart.AddItemAsync(customer.Id, new AddCartItemRequest { ProductVariantId = variant.Id, Quantity = 1 });
            Assert.Equal(100, cartSummary.Subtotal);

            var orderService = new OrderService(db, new CouponService(db), new OrderFactory());
            var order = await orderService.CheckoutAsync(customer.Id, new CheckoutRequest
            {
                FullName = "Test Customer", Phone = "555-0100", AddressLine1 = "1 Test Street", City = "Lahore",
                Country = "Pakistan", CouponCode = coupon.Code, PaymentMethod = PaymentMethods.CashOnDelivery
            });
            Assert.Equal(80, order.TotalAmount);
            Assert.Equal(OrderStatus.Pending.ToString(), order.Status);
            Assert.Equal(4, await db.Inventories.Where(i => i.ProductVariantId == variant.Id).Select(i => i.Quantity).SingleAsync());
            Assert.Equal(1, await db.Coupons.Where(item => item.Id == coupon.Id).Select(item => item.TimesUsed).SingleAsync());

            httpContext.User = Principal(customer.Id, Roles.Customer);
            var orders = new OrdersController(db, orderService, currentUser, new PaymentService(db, TestStorage.Local(new TestHostEnvironment()))) { ControllerContext = new ControllerContext { HttpContext = httpContext } };
            Assert.IsType<OkObjectResult>(await orders.GetById(order.Id));
            httpContext.User = Principal(otherCustomer.Id, Roles.Customer);
            await Assert.ThrowsAsync<ApiException>(() => orders.GetById(order.Id));

            await orderService.CancelOrderAsync(customer.Id, order.Id, "test cleanup", isAdmin: false);
            Assert.Equal(5, await db.Inventories.Where(i => i.ProductVariantId == variant.Id).Select(i => i.Quantity).SingleAsync());
            Assert.Equal(0, await db.Coupons.Where(item => item.Id == coupon.Id).Select(item => item.TimesUsed).SingleAsync());
            var remainingCart = await cart.GetCartAsync(customer.Id, null);
            Assert.Empty(remainingCart.Items);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static ClaimsPrincipal Principal(int userId, string role) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role)], "integration-test"));
}


internal sealed class TestHostEnvironment : IWebHostEnvironment
{
    public string EnvironmentName { get; set; } = "Development";
    public string ApplicationName { get; set; } = "Rabbent.Api.IntegrationTests";
    public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "rabbent-tests");
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    public string WebRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "rabbent-tests-www");
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
}