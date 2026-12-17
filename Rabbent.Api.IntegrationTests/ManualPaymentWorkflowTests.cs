using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Controllers;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.IntegrationTests;

public sealed class ManualPaymentWorkflowTests
{
    [Fact]
    public async Task ManualTransferCheckoutReceiptVerificationAndDuplicateReference_WorkAgainstSqlServer()
    {
        var rootConnection = Environment.GetEnvironmentVariable("RABBENT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(rootConnection))
            throw new InvalidOperationException("Set RABBENT_TEST_CONNECTION to a SQL Server instance with permission to create and drop an isolated test database.");

        var suffix = Guid.NewGuid().ToString("N");
        var connectionBuilder = new SqlConnectionStringBuilder(rootConnection)
        {
            InitialCatalog = $"Rabbent_PaymentTests_{suffix}"
        };
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connectionBuilder.ConnectionString).Options;
        await using var db = new AppDbContext(options);
        var receiptRoot = Path.Combine(Path.GetTempPath(), $"rabbent-payment-tests-{suffix}");
        var host = new TestHostEnvironment { ContentRootPath = receiptRoot };

        try
        {
            await db.Database.MigrateAsync();
            db.DeliveryLocations.AddRange(TestStorage.FreeArea("Lahore"), TestStorage.FreeArea("Karachi"));
            await db.SaveChangesAsync();

            var paymentService = new PaymentService(db, TestStorage.Local(host));
            await paymentService.UpdateSettingAsync(new UpdatePaymentSettingRequest
            {
                PaymentMethod = PaymentMethods.JazzCash,
                IsEnabled = true,
                AccountHolderName = "Test Merchant",
                AccountNumber = "TEST-ACCOUNT-NOT-REAL",
                Instructions = "Use this test account only in the isolated database."
            });

            var hasher = new PasswordHasherService();
            var customer = new User
            {
                FullName = "Manual Customer", Email = $"manual-{suffix}@example.test",
                PasswordHash = hasher.Hash("test password"), Role = Roles.Customer
            };
            var otherCustomer = new User
            {
                FullName = "Other Customer", Email = $"other-{suffix}@example.test",
                PasswordHash = hasher.Hash("test password"), Role = Roles.Customer
            };
            var admin = new User
            {
                FullName = "Test Admin", Email = $"admin-{suffix}@example.test",
                PasswordHash = hasher.Hash("test password"), Role = Roles.Admin
            };

            var category = new Category { Name = $"Manual {suffix}", IsActive = true };
            var product = new Product { Name = "Manual payment product", Category = category, Price = 100, IsActive = true };
            var variant = new ProductVariant
            {
                Product = product, Size = "M", Color = "Black", Sku = $"PAY-{suffix}"[..30], IsActive = true,
                Inventory = new Inventory { Quantity = 10, LowStockThreshold = 1 }
            };
            var secondVariant = new ProductVariant
            {
                Product = product, Size = "L", Color = "Black", Sku = $"PAY2-{suffix}"[..30], IsActive = true,
                Inventory = new Inventory { Quantity = 10, LowStockThreshold = 1 }
            };
            db.Users.AddRange(customer, otherCustomer, admin);
            db.Categories.Add(category);
            db.Products.Add(product);
            db.ProductVariants.AddRange(variant, secondVariant);
            await db.SaveChangesAsync();

            var cart = new CartService(db);
            await cart.AddItemAsync(customer.Id, new AddCartItemRequest { ProductVariantId = variant.Id, Quantity = 1 });
            var orderService = new OrderService(db, new CouponService(db), new OrderFactory());

            var reference = $"TXN-{suffix}";
            var transferredAt = DateTime.UtcNow.AddMinutes(-5);
            var order = await orderService.CheckoutAsync(customer.Id, new CheckoutRequest
            {
                FullName = "Manual Customer", Phone = "555-0100", AddressLine1 = "1 Test Street",
                City = "Lahore", Country = "Pakistan", PaymentMethod = "jazzcash",
                PaymentReference = reference, PaymentTransferredAt = transferredAt
            });

            Assert.Equal(PaymentMethods.JazzCash, order.PaymentMethod);
            Assert.Equal(PaymentStatuses.AwaitingReceipt, order.PaymentStatus);
            Assert.Equal(reference, order.PaymentReference);
            Assert.False(order.HasPaymentReceipt);
            Assert.Equal(100, order.TotalAmount);

            await Assert.ThrowsAsync<ApiException>(() => orderService.UpdateStatusAsync(order.Id, OrderStatus.Processing));
            await Assert.ThrowsAsync<ApiException>(() => paymentService.VerifyPaymentAsync(admin.Id, "Test Admin", order.Id, null));

            var invalidReceipt = CreateFile("not a receipt"u8.ToArray(), "receipt.txt", "text/plain");
            var invalidError = await Assert.ThrowsAsync<ApiException>(() => paymentService.SubmitReceiptAsync(customer.Id, order.Id, invalidReceipt, null, null));
            Assert.Equal(StatusCodes.Status400BadRequest, invalidError.StatusCode);

            var receipt = CreateFile(TestReceipts.Png(), "receipt.png", "image/png");
            var submitted = await paymentService.SubmitReceiptAsync(customer.Id, order.Id, receipt, null, null);
            Assert.True(submitted.HasPaymentReceipt);
            Assert.Equal("receipt.png", submitted.PaymentReceiptOriginalName);
            Assert.Equal(PaymentStatuses.AwaitingVerification, submitted.PaymentStatus);

            var ownerReceipt = await paymentService.GetReceiptAsync(customer.Id, false, order.Id);
            var adminReceipt = await paymentService.GetReceiptAsync(admin.Id, true, order.Id);
            Assert.Equal("image/png", ownerReceipt.ContentType);
            Assert.Equal(ownerReceipt.Content, adminReceipt.Content);
            await Assert.ThrowsAsync<ApiException>(() => paymentService.GetReceiptAsync(otherCustomer.Id, false, order.Id));

            var verifyMethod = typeof(OrdersController).GetMethod(nameof(OrdersController.VerifyPayment), BindingFlags.Public | BindingFlags.Instance);
            var authorize = Assert.IsType<AuthorizeAttribute>(verifyMethod!.GetCustomAttributes(typeof(AuthorizeAttribute), true).Single());
            Assert.Contains(Roles.Admin, authorize.Roles!.Split(','));

            var verified = await paymentService.VerifyPaymentAsync(admin.Id, "Test Admin", order.Id, "receipt checked");
            Assert.Equal(PaymentStatuses.Verified, verified.PaymentStatus);
            Assert.Equal(OrderStatus.Confirmed.ToString(), verified.Status);
            Assert.NotNull(verified.PaymentVerifiedAt);
            Assert.Equal("Test Admin", verified.PaymentVerifiedByName);
            await orderService.UpdateStatusAsync(order.Id, OrderStatus.Processing);
            await Assert.ThrowsAsync<ApiException>(() => paymentService.VerifyPaymentAsync(admin.Id, "Test Admin", order.Id, null));

            await cart.AddItemAsync(otherCustomer.Id, new AddCartItemRequest { ProductVariantId = secondVariant.Id, Quantity = 1 });
            var duplicateError = await Assert.ThrowsAsync<ApiException>(() => orderService.CheckoutAsync(otherCustomer.Id, new CheckoutRequest
            {
                FullName = "Other Customer", Phone = "555-0101", AddressLine1 = "2 Test Street",
                City = "Karachi", Country = "Pakistan", PaymentMethod = PaymentMethods.JazzCash,
                PaymentReference = reference, PaymentTransferredAt = transferredAt
            }));
            Assert.Equal(StatusCodes.Status409Conflict, duplicateError.StatusCode);

            Assert.Equal(2, await db.OrderPaymentAudits.CountAsync(a => a.OrderId == order.Id));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
            if (Directory.Exists(receiptRoot)) Directory.Delete(receiptRoot, recursive: true);
        }
    }

    private static IFormFile CreateFile(byte[] bytes, string fileName, string contentType)
    {
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "receipt", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }
}
