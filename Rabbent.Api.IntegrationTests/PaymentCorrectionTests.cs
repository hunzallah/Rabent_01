using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;
using static Rabbent.Api.IntegrationTests.PaymentApiFactory;

namespace Rabbent.Api.IntegrationTests;

public sealed class PaymentCorrectionTests(PaymentApiFactory api) : IClassFixture<PaymentApiFactory>
{
    private static string NewReference() => $"TXN-{Guid.NewGuid():N}"[..20];
    private static string Status(JsonElement order) => order.GetProperty("paymentStatus").GetString()!;
    private static async Task<JsonElement> OrderAsync(HttpClient http, int id) => await JsonAsync(await http.GetAsync($"/api/orders/{id}"));

    private async Task SetStatusAsync(int id, string status) =>
        await JsonAsync(await api.Admin().PutAsJsonAsync($"/api/orders/admin/{id}/status", new { status }));

    [Theory]
    [InlineData(PaymentMethods.JazzCash)]
    [InlineData(PaymentMethods.Easypaisa)]
    public async Task Transfer_GoesFromReceiptNeededToVerified(string method)
    {
        var (_, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, method, NewReference());
        var order = await OrderAsync(http, id);
        Assert.Equal(PaymentStatuses.AwaitingReceipt, Status(order));
        Assert.False(order.GetProperty("hasPaymentReceipt").GetBoolean());
        await JsonAsync(await api.ReviewAsync(id, approve: true), 409);

        Assert.Equal(PaymentStatuses.AwaitingVerification, Status(await JsonAsync(await UploadAsync(http, id, TestReceipts.Png()))));
        var verified = await JsonAsync(await api.ReviewAsync(id, approve: true));
        Assert.Equal(PaymentStatuses.Verified, Status(verified));
        Assert.Equal("Confirmed", verified.GetProperty("status").GetString());

        await JsonAsync(await api.ReviewAsync(id, approve: false), 409);
        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png()), 409);
    }

    [Fact]
    public async Task SimultaneousCheckouts_WithOneReference_CreateExactlyOneOrder()
    {
        var reference = NewReference();
        var customers = new List<HttpClient>();
        for (var i = 0; i < 8; i++) customers.Add((await api.CustomerAsync()).Http);

        // A different spelling of the same reference must not get around the rule.
        var responses = await Task.WhenAll(customers.Select((http, i) => http.PostAsJsonAsync("/api/orders/checkout",
            Checkout(PaymentMethods.JazzCash, i % 2 == 0 ? reference : $" {reference.ToLowerInvariant().Replace("-", " ")} "))));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        var key = PaymentRules.ReferenceKey(PaymentMethods.JazzCash, reference);
        await api.WithDbAsync(async db => Assert.Equal(1, await db.Orders.CountAsync(o => o.PaymentReferenceKey == key)));
    }

    [Fact]
    public async Task SimultaneousCheckouts_WithDifferentReferences_AllSucceed()
    {
        var customers = new List<HttpClient>();
        for (var i = 0; i < 6; i++) customers.Add((await api.CustomerAsync()).Http);
        var responses = await Task.WhenAll(customers.Select(http =>
            http.PostAsJsonAsync("/api/orders/checkout", Checkout(PaymentMethods.Easypaisa, NewReference()))));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
    }

    [Fact]
    public async Task Database_RefusesDuplicateReference_WithoutTheServiceChecks()
    {
        var a = await PlaceAsync((await api.CustomerAsync()).Http, PaymentMethods.JazzCash, NewReference());
        var b = await PlaceAsync((await api.CustomerAsync()).Http, PaymentMethods.JazzCash, NewReference());
        await api.WithDbAsync(async db =>
        {
            var key = (await db.Orders.SingleAsync(o => o.Id == a)).PaymentReferenceKey;
            (await db.Orders.SingleAsync(o => o.Id == b)).PaymentReferenceKey = key;
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.True(SqlErrors.IsUniqueViolation(error, PaymentRules.ReferenceIndexName));
        });
    }

    [Fact]
    public async Task RejectedPayment_CannotBeApproved_OnceItsReferenceIsUsedElsewhere()
    {
        var reference = NewReference();
        var (_, first) = await api.CustomerAsync();
        var (_, second) = await api.CustomerAsync();
        var rejected = await PlaceAsync(first, PaymentMethods.JazzCash, reference);
        await JsonAsync(await UploadAsync(first, rejected, TestReceipts.Png()));
        await JsonAsync(await api.ReviewAsync(rejected, approve: false));

        var other = await PlaceAsync(second, PaymentMethods.JazzCash, reference);
        await JsonAsync(await api.ReviewAsync(rejected, approve: true), 409);
        await JsonAsync(await UploadAsync(first, rejected, TestReceipts.Png(), reference: reference), 409);

        Assert.Equal(PaymentStatuses.Rejected, Status(await OrderAsync(first, rejected)));
        Assert.Equal(PaymentStatuses.AwaitingReceipt, Status(await OrderAsync(second, other)));
    }

    [Fact]
    public async Task RejectedPayment_ShowsReason_AndCanBeResubmittedAndApproved()
    {
        var (_, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, PaymentMethods.Easypaisa, NewReference());
        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png()));
        await JsonAsync(await api.ReviewAsync(id, approve: false));

        var listed = (await JsonAsync(await http.GetAsync("/api/orders"))).GetProperty("items")[0];
        Assert.Equal(PaymentStatuses.Rejected, Status(listed));
        Assert.Equal("Amount does not match", listed.GetProperty("paymentRejectionReason").GetString());

        var again = await JsonAsync(await UploadAsync(http, id, TestReceipts.Png(2), reference: NewReference()));
        Assert.Equal(PaymentStatuses.AwaitingVerification, Status(again));
        Assert.Equal(JsonValueKind.Null, again.GetProperty("paymentRejectionReason").ValueKind);
        Assert.Equal(PaymentStatuses.Verified, Status(await JsonAsync(await api.ReviewAsync(id, approve: true))));
    }

    [Fact]
    public async Task CompetingReviews_LeaveOneConsistentResult()
    {
        for (var round = 0; round < 5; round++)
        {
            var (_, http) = await api.CustomerAsync();
            var id = await PlaceAsync(http, PaymentMethods.JazzCash, NewReference());
            await JsonAsync(await UploadAsync(http, id, TestReceipts.Png()));
            var responses = await Task.WhenAll(api.ReviewAsync(id, true), api.ReviewAsync(id, true), api.ReviewAsync(id, false));

            // Reject then approve is a valid sequence, so one or two reviews may succeed, but never two approvals.
            Assert.True(responses.Take(2).Count(r => r.IsSuccessStatusCode) <= 1);
            Assert.All(responses.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
            await api.WithDbAsync(async db =>
            {
                var order = await db.Orders.SingleAsync(o => o.Id == id);
                Assert.Equal(order.PaymentStatus == PaymentStatuses.Verified, order.PaymentReferenceKey is not null);
                Assert.Equal(responses.Count(r => r.IsSuccessStatusCode),
                    await db.OrderPaymentAudits.CountAsync(a => a.OrderId == id && a.Action != "ReceiptSubmitted"));
            });
        }
    }

    [Fact]
    public async Task StaleApproval_IsRefused()
    {
        var (_, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, PaymentMethods.JazzCash, NewReference());
        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png()));

        // The customer cancels after the reviewer loaded the order but before the approval is saved.
        await using var db = api.CreateDb(new BeforeSave(async () =>
            (await http.PostAsJsonAsync($"/api/orders/{id}/cancel", new { reason = "Changed my mind" })).EnsureSuccessStatusCode()));
        var service = new PaymentService(db, TestStorage.Local(new TestHostEnvironment()));
        var error = await Assert.ThrowsAsync<ApiException>(() => service.VerifyPaymentAsync(api.AdminId, "Admin", id, null));
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(PaymentStatuses.Cancelled, Status(await OrderAsync(http, id)));
    }

    [Fact]
    public async Task CashOnDelivery_IsCollectedOnlyOnDelivery()
    {
        var (_, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, PaymentMethods.CashOnDelivery);
        foreach (var status in new[] { "Confirmed", "Processing", "Shipped" })
        {
            await SetStatusAsync(id, status);
            Assert.Equal(PaymentStatuses.AwaitingCollection, Status(await OrderAsync(http, id)));
        }
        await SetStatusAsync(id, "Delivered");
        var order = await OrderAsync(http, id);
        Assert.Equal(PaymentStatuses.Collected, Status(order));
        Assert.EndsWith("Z", order.GetProperty("paymentCollectedAt").GetString());
        await api.WithDbAsync(async db => Assert.Equal(api.AdminId,
            (await db.OrderPaymentAudits.SingleAsync(a => a.OrderId == id && a.Action == "CashCollected")).ActorUserId));
    }

    [Fact]
    public async Task CancelledUnpaidOrder_ReleasesItsReference()
    {
        var reference = NewReference();
        var (_, first) = await api.CustomerAsync();
        var id = await PlaceAsync(first, PaymentMethods.JazzCash, reference);
        await JsonAsync(await first.PostAsJsonAsync($"/api/orders/{id}/cancel", new { reason = "Wrong size" }));
        Assert.Equal(PaymentStatuses.Cancelled, Status(await OrderAsync(first, id)));
        await JsonAsync(await UploadAsync(first, id, TestReceipts.Png()), 409);
        await PlaceAsync((await api.CustomerAsync()).Http, PaymentMethods.JazzCash, reference);
    }

    [Fact]
    public async Task InvalidReceipts_AreRefused_AndTheOrderCanStillBePaid()
    {
        var (_, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, PaymentMethods.JazzCash, NewReference());
        var png = TestReceipts.Png();

        // Content that is not an image, whatever it claims to be.
        await JsonAsync(await UploadAsync(http, id, "<html><script>alert(1)</script></html>"u8.ToArray()), 400);
        // Real image bytes with a disagreeing extension or type.
        await JsonAsync(await UploadAsync(http, id, png, "receipt.pdf", "application/pdf"), 400);
        await JsonAsync(await UploadAsync(http, id, png, "receipt.png", "image/jpeg"), 400);
        await JsonAsync(await UploadAsync(http, id, png, "receipt.exe"), 400);
        // Name, size and reference limits.
        await JsonAsync(await UploadAsync(http, id, png, new string('a', 170) + ".png"), 400);
        await JsonAsync(await UploadAsync(http, id, []), 400);
        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png(size: 5 * 1024 * 1024 + 1)), 400);
        await JsonAsync(await UploadAsync(http, id, png, reference: new string('9', 81)), 400);
        await JsonAsync(await http.PostAsync($"/api/orders/{id}/payment-receipt",
            new MultipartFormDataContent { { new StringContent("x"), "paymentReference" } }), 400);

        var order = await OrderAsync(http, id);
        Assert.Equal(PaymentStatuses.AwaitingReceipt, Status(order));
        Assert.False(order.GetProperty("hasPaymentReceipt").GetBoolean());

        // Exactly at the limit is fine.
        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png(size: 5 * 1024 * 1024)));
    }

    [Fact]
    public async Task ReplacingAReceipt_RemovesTheOldFileOnlyAfterSuccess()
    {
        var (customerId, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, PaymentMethods.JazzCash, NewReference());
        var orderNumber = (await OrderAsync(http, id)).GetProperty("orderNumber").GetString();
        string[] Files() => Directory.GetFiles(api.ContentRoot, $"{orderNumber}-*", SearchOption.AllDirectories);
        async Task<byte> MarkerAsync() => (await http.GetByteArrayAsync($"/api/orders/{id}/payment-receipt"))[^1];

        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png(1)));
        Assert.Equal(1, await MarkerAsync());

        // A validation failure keeps the stored receipt.
        await JsonAsync(await UploadAsync(http, id, "broken"u8.ToArray()), 400);
        Assert.Equal(1, await MarkerAsync());

        // So does a database failure after the new file was written, and it leaves no stray file.
        await using (var db = api.CreateDb(new BeforeSave(() => throw new DbUpdateException("simulated outage"))))
        {
            var bytes = TestReceipts.Png(9);
            var file = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "receipt", "new.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
            var service = new PaymentService(db, TestStorage.Local(new TestHostEnvironment { ContentRootPath = api.ContentRoot }));
            await Assert.ThrowsAsync<DbUpdateException>(() => service.SubmitReceiptAsync(customerId, id, file, null, null));
        }
        Assert.Equal(1, await MarkerAsync());
        Assert.Single(Files());

        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png(2)));
        Assert.Equal(2, await MarkerAsync());
        Assert.Single(Files());
    }

    [Fact]
    public async Task Receipts_AreVisibleOnlyToTheOwnerAndAdmins()
    {
        var (_, owner) = await api.CustomerAsync();
        var (_, stranger) = await api.CustomerAsync();
        var id = await PlaceAsync(owner, PaymentMethods.JazzCash, NewReference());
        await JsonAsync(await UploadAsync(owner, id, TestReceipts.Png()));
        var url = $"/api/orders/{id}/payment-receipt";

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(stranger, id, TestReceipts.Png())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.Admin().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync($"/api/orders/admin/{id}/verify-payment", new { })).StatusCode);
    }

    [Fact]
    public async Task PaymentSettings_AreAdminOnly_AndNeedAccountDetails()
    {
        const string url = "/api/payments/admin/settings";
        var (_, customer) = await api.CustomerAsync();
        var empty = new { paymentMethod = "JazzCash", isEnabled = true, accountHolderName = "", accountNumber = "" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().PutAsJsonAsync(url, empty)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PutAsJsonAsync(url, empty)).StatusCode);
        await JsonAsync(await api.Admin().PutAsJsonAsync(url, empty), 400);
        await JsonAsync(await api.Admin().PutAsJsonAsync(url, new { paymentMethod = "JazzCash", isEnabled = true, accountHolderName = "", accountNumber = "123" }), 400);

        try
        {
            await api.SetMethodAsync(PaymentMethods.JazzCash, enabled: false);
            var method = (await JsonAsync(await api.CreateClient().GetAsync("/api/payments/manual-methods"))).GetProperty("methods")
                .EnumerateArray().Single(m => m.GetProperty("paymentMethod").GetString() == "JazzCash");
            Assert.False(method.GetProperty("isEnabled").GetBoolean());
            Assert.Equal(JsonValueKind.Null, method.GetProperty("accountNumber").ValueKind);
            await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Checkout(PaymentMethods.JazzCash, NewReference())), 400);
        }
        finally { await api.SetMethodAsync(PaymentMethods.JazzCash, enabled: true); }
    }

    [Fact]
    public async Task Revenue_CountsOnlyReceivedMoney()
    {
        async Task<(decimal Dashboard, decimal Report)> RevenueAsync() => (
            (await JsonAsync(await api.Admin().GetAsync("/api/admin/dashboard"))).GetProperty("totalRevenue").GetDecimal(),
            (await JsonAsync(await api.Admin().GetAsync("/api/admin/revenue"))).GetProperty("totalRevenue").GetDecimal());
        var start = await RevenueAsync();

        var (_, http) = await api.CustomerAsync();
        var transfer = await PlaceAsync(http, PaymentMethods.JazzCash, NewReference());
        var cod = await PlaceAsync((await api.CustomerAsync()).Http, PaymentMethods.CashOnDelivery);
        Assert.Equal(start, await RevenueAsync());
        await JsonAsync(await UploadAsync(http, transfer, TestReceipts.Png()));
        Assert.Equal(start, await RevenueAsync());
        await JsonAsync(await api.ReviewAsync(transfer, approve: false));
        Assert.Equal(start, await RevenueAsync());

        await JsonAsync(await api.ReviewAsync(transfer, approve: true));
        Assert.Equal((start.Dashboard + 1250, start.Report + 1250), await RevenueAsync());
        foreach (var status in new[] { "Confirmed", "Processing", "Shipped", "Delivered" }) await SetStatusAsync(cod, status);
        Assert.Equal((start.Dashboard + 2500, start.Report + 2500), await RevenueAsync());
    }

    [Fact]
    public async Task Quote_MatchesTheOrderTotal_AndAStaleTotalIsRefused()
    {
        var (_, http) = await api.CustomerAsync();
        var quote = await JsonAsync(await http.PostAsJsonAsync("/api/orders/quote", new { city = "lahore" }));
        Assert.Equal(250, quote.GetProperty("deliveryFee").GetDecimal());
        Assert.Equal(1250, quote.GetProperty("totalAmount").GetDecimal());
        await JsonAsync(await http.PostAsJsonAsync("/api/orders/quote", new { }), 400);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().PostAsJsonAsync("/api/orders/quote", new { city = "Lahore" })).StatusCode);

        var reference = NewReference();
        await JsonAsync(await http.PostAsJsonAsync("/api/orders/checkout", Checkout(PaymentMethods.JazzCash, reference, 1000)), 409);
        var order = await JsonAsync(await http.PostAsJsonAsync("/api/orders/checkout", Checkout(PaymentMethods.JazzCash, reference, 1250)), 201);
        Assert.Equal(1250, order.GetProperty("totalAmount").GetDecimal());
    }

    [Fact]
    public async Task Checkout_CanSaveANewAddress_AndRollsItBackOnFailure()
    {
        var (customerId, http) = await api.CustomerAsync();
        object Request(decimal expectedTotal) => new
        {
            fullName = "Test Customer", phone = "555-0100", addressLine1 = "1 Test Street", city = "Lahore",
            paymentMethod = PaymentMethods.CashOnDelivery, saveAddress = true, expectedTotal
        };
        await JsonAsync(await http.PostAsJsonAsync("/api/orders/checkout", Request(1)), 409);
        await api.WithDbAsync(async db => Assert.False(await db.Addresses.AnyAsync(a => a.UserId == customerId)));

        var id = (await JsonAsync(await http.PostAsJsonAsync("/api/orders/checkout", Request(1250)), 201)).GetProperty("id").GetInt32();
        await api.WithDbAsync(async db =>
        {
            var address = await db.Addresses.SingleAsync(a => a.UserId == customerId);
            Assert.Equal(address.Id, (await db.Orders.SingleAsync(o => o.Id == id)).AddressId);
        });
    }

    [Fact]
    public async Task Timestamps_AreReturnedAsUtc_AndDoNotDriftOnResubmission()
    {
        var (_, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, PaymentMethods.JazzCash, NewReference());
        for (var i = 0; i < 2; i++)
        {
            await JsonAsync(await UploadAsync(http, id, TestReceipts.Png()));
            Assert.Equal("2026-12-01T10:30:00Z", (await OrderAsync(http, id)).GetProperty("paymentSubmittedAt").GetString());
        }
    }

    [Fact]
    public async Task Swagger_DescribesTheReceiptUpload()
    {
        var document = await JsonAsync(await api.CreateClient().GetAsync("/swagger/v1/swagger.json"));
        var body = document.GetProperty("paths").GetProperty("/api/orders/{id}/payment-receipt").GetProperty("post").GetProperty("requestBody");
        Assert.True(body.GetProperty("content").TryGetProperty("multipart/form-data", out _));
    }

    [Fact]
    public async Task DeletingAReviewer_KeepsPaymentHistory()
    {
        var reviewerId = 0;
        await api.WithDbAsync(async db =>
        {
            var reviewer = new User { FullName = "Former Admin", Email = $"{Guid.NewGuid():N}@example.test", PasswordHash = "unused", Role = Roles.Admin };
            db.Users.Add(reviewer);
            await db.SaveChangesAsync();
            reviewerId = reviewer.Id;
        });
        var (_, http) = await api.CustomerAsync();
        var id = await PlaceAsync(http, PaymentMethods.JazzCash, NewReference());
        await JsonAsync(await UploadAsync(http, id, TestReceipts.Png()));
        await JsonAsync(await api.ClientFor(reviewerId, Roles.Admin).PostAsJsonAsync($"/api/orders/admin/{id}/verify-payment", new { notes = "ok" }));

        var deleted = await api.Admin().DeleteAsync($"/api/users/{reviewerId}");
        Assert.True(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync());
        await api.WithDbAsync(async db =>
        {
            var audit = await db.OrderPaymentAudits.SingleAsync(a => a.OrderId == id && a.Action == "PaymentVerified");
            Assert.Null(audit.ActorUserId);
            Assert.Equal($"Admin {reviewerId}", audit.ActorName);
        });
        Assert.Equal(PaymentStatuses.Verified, Status(await OrderAsync(http, id)));
    }

    /// <summary>Runs a step once, immediately before the first save of the context under test.</summary>
    private sealed class BeforeSave(Func<Task> action) : SaveChangesInterceptor
    {
        private bool _done;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!_done) { _done = true; await action(); }
            return result;
        }
    }
}
