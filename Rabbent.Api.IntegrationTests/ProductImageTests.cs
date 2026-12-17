using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Models;
using static Rabbent.Api.IntegrationTests.PaymentApiFactory;

namespace Rabbent.Api.IntegrationTests;

public sealed class ProductImageTests(PaymentApiFactory api) : IClassFixture<PaymentApiFactory>
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[40]];
    private static readonly byte[] Webp = [.. "RIFF"u8, 40, 0, 0, 0, .. "WEBPVP8 "u8, .. new byte[40]];

    [Fact]
    public async Task UploadedImages_AppearInCatalogueCartWishlistAndOrder()
    {
        var (_, customer) = await api.CustomerAsync();
        var productId = (await JsonAsync(await customer.GetAsync("/api/cart"))).GetProperty("items")[0].GetProperty("productId").GetInt32();

        var gallery = await JsonAsync(await AddAsync(api.Admin(), productId, ("front.png", "image/png", TestReceipts.Png()), ("side.jpeg", "image/jpeg", Jpeg), ("back.webp", "image/webp", Webp)), 201);
        Assert.Equal(3, gallery.GetArrayLength());
        Assert.True(gallery[0].GetProperty("isPrimary").GetBoolean());
        Assert.True(gallery[0].GetProperty("isUploaded").GetBoolean());
        var main = gallery[0].GetProperty("url").GetString()!;

        var picture = await api.CreateClient().GetAsync(main);
        Assert.Equal("image/png", picture.Content.Headers.ContentType?.MediaType);
        Assert.Equal(TestReceipts.Png(), await picture.Content.ReadAsByteArrayAsync());
        Assert.Contains("immutable", picture.Headers.CacheControl!.ToString());
        Assert.Equal("nosniff", picture.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(["image/png", "image/jpeg", "image/webp"], await Task.WhenAll(Urls(gallery).Select(async url =>
            (await api.CreateClient().GetAsync(url)).Content.Headers.ContentType!.MediaType!)));

        var detail = await JsonAsync(await api.CreateClient().GetAsync($"/api/products/{productId}"));
        Assert.Equal(main, detail.GetProperty("imageUrl").GetString());
        Assert.Equal(3, detail.GetProperty("images").GetArrayLength());
        var list = await JsonAsync(await api.CreateClient().GetAsync("/api/products?pageSize=50&sortBy=newest"));
        Assert.Equal(main, list.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == productId).GetProperty("imageUrl").GetString());
        Assert.Equal(main, (await JsonAsync(await customer.GetAsync("/api/cart"))).GetProperty("items")[0].GetProperty("imageUrl").GetString());
        var wish = await customer.PostAsJsonAsync("/api/wishlist", new { productId });
        Assert.True(wish.IsSuccessStatusCode);
        Assert.Contains(main, await customer.GetStringAsync("/api/wishlist"));

        var order = await JsonAsync(await customer.PostAsJsonAsync("/api/orders/checkout", Checkout("COD")), 201);
        Assert.Equal(main, order.GetProperty("items")[0].GetProperty("imageUrl").GetString());

        // SQL Server holds the address only, never the picture itself.
        await api.WithDbAsync(async db => Assert.All(await db.ProductImages.Where(i => i.ProductId == productId).ToListAsync(), i => Assert.StartsWith("/media/products/", i.Url)));
    }

    [Fact]
    public async Task OnlyAdmins_CanChangeImages()
    {
        var productId = await NewProductAsync();
        var (_, customer) = await api.CustomerAsync();
        await AddAsync(api.Admin(), productId, ("a.png", "image/png", TestReceipts.Png()));
        foreach (var (client, status) in new[] { (api.CreateClient(), 401), (customer, 403) })
        {
            await JsonAsync(await AddAsync(client, productId, ("a.png", "image/png", TestReceipts.Png())), status);
            await JsonAsync(await ReplaceAsync(client, productId, 0), status);
            await JsonAsync(await client.PutAsync($"/api/products/{productId}/images/0/primary", null), status);
            await JsonAsync(await client.DeleteAsync($"/api/products/{productId}/images/0"), status);
        }
    }

    [Fact]
    public async Task InvalidFiles_AreRefused_AndNothingIsStored()
    {
        var productId = await NewProductAsync();
        var before = StoredFiles().Length;
        var png = TestReceipts.Png();
        var bad = new (string Name, string Type, byte[] Bytes)[]
        {
            ("page.png", "image/png", "<script>alert(1)</script>"u8.ToArray()),
            ("file.pdf", "application/pdf", "%PDF-1.7 test"u8.ToArray()),
            ("photo.jpg", "image/jpeg", png),
            ("photo.png", "image/jpeg", png),
            ("photo.svg", "image/svg+xml", "<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray()),
            ("run.png.exe", "image/png", png),
            ("empty.png", "image/png", []),
            ("huge.png", "image/png", TestReceipts.Png(size: 5 * 1024 * 1024 + 1))
        };
        foreach (var file in bad)
            await JsonAsync(await AddAsync(api.Admin(), productId, ("good.png", "image/png", png), file), 400);
        await JsonAsync(await AddAsync(api.Admin(), productId), 400);
        await JsonAsync(await AddAsync(api.Admin(), productId, [.. Enumerable.Repeat(("a.png", "image/png", png), 11)]), 400);
        await JsonAsync(await AddAsync(api.Admin(), 999_999, ("a.png", "image/png", png)), 404);
        Assert.Equal(before, StoredFiles().Length);
    }

    [Fact]
    public async Task ClientFileNames_NeverReachStorage_AndOtherFilesCannotBeRead()
    {
        var productId = await NewProductAsync();
        var gallery = await JsonAsync(await AddAsync(api.Admin(), productId, ("..\\..\\evil.png", "image/png", TestReceipts.Png())), 201);
        Assert.Matches("^/media/products/[0-9a-f]{32}\\.png$", gallery[0].GetProperty("url").GetString());

        var receipts = Directory.CreateDirectory(Path.Combine(api.ContentRoot, "App_Data", "payment-receipts")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(receipts, "secret.png"), TestReceipts.Png());
        foreach (var path in new[] { "..%2Fpayment-receipts%2Fsecret.png", "..%5Cpayment-receipts%5Csecret.png", "secret.png", $"{new string('a', 32)}.png" })
            Assert.Equal(404, (int)(await api.CreateClient().GetAsync($"/media/products/{path}")).StatusCode);
    }

    [Fact]
    public async Task ReplaceSetPrimaryAndDelete_KeepTheGalleryAndFilesConsistent()
    {
        var productId = await NewProductAsync();
        var admin = api.Admin();
        var gallery = await JsonAsync(await AddAsync(admin, productId, ("1.png", "image/png", TestReceipts.Png(1)), ("2.png", "image/png", TestReceipts.Png(2))), 201);
        var (first, second) = (Urls(gallery)[0], Urls(gallery)[1]);

        gallery = await JsonAsync(await ReplaceAsync(admin, productId, gallery[0].GetProperty("id").GetInt32()));
        var replaced = Urls(gallery)[0];
        Assert.NotEqual(first, replaced);
        Assert.True(gallery[0].GetProperty("isPrimary").GetBoolean());
        Assert.False(Exists(first));

        gallery = await JsonAsync(await admin.PutAsync($"/api/products/{productId}/images/{gallery[1].GetProperty("id").GetInt32()}/primary", null));
        Assert.Equal(second, Urls(gallery)[0]);

        gallery = await JsonAsync(await admin.DeleteAsync($"/api/products/{productId}/images/{gallery[0].GetProperty("id").GetInt32()}"));
        Assert.Equal([replaced], Urls(gallery));
        Assert.False(Exists(second));
        Assert.Equal(replaced, (await JsonAsync(await admin.GetAsync($"/api/products/{productId}"))).GetProperty("imageUrl").GetString());

        Assert.Equal(204, (int)(await admin.DeleteAsync($"/api/products/{productId}")).StatusCode);
        Assert.False(Exists(replaced));
    }

    [Fact]
    public async Task AnImageUsedByAnotherProduct_IsNotDeleted()
    {
        var admin = api.Admin();
        var owner = await NewProductAsync();
        var url = Urls(await JsonAsync(await AddAsync(admin, owner, ("1.png", "image/png", TestReceipts.Png())), 201))[0];
        var borrower = await NewProductAsync(url);

        await JsonAsync(await admin.DeleteAsync($"/api/products/{owner}/images/0"));
        Assert.True(Exists(url));
        Assert.Equal(204, (int)(await admin.DeleteAsync($"/api/products/{borrower}")).StatusCode);
        Assert.False(Exists(url));
    }

    [Fact]
    public async Task ExternalImageUrls_KeepWorkingNextToUploads()
    {
        var admin = api.Admin();
        const string external = "https://images.example.test/shirt.jpg";
        var productId = await NewProductAsync(external);
        // A product saved before galleries existed has no gallery row.
        await api.WithDbAsync(db => db.ProductImages.Where(i => i.ProductId == productId).ExecuteDeleteAsync());

        var gallery = (await JsonAsync(await admin.GetAsync($"/api/products/{productId}"))).GetProperty("images");
        Assert.Equal([external], Urls(gallery));
        gallery = await JsonAsync(await AddAsync(admin, productId, ("1.png", "image/png", TestReceipts.Png())), 201);
        Assert.Equal(external, Urls(gallery)[0]);
        Assert.Equal(2, gallery.GetArrayLength());

        await UpdateUrlAsync(admin, productId, "https://images.example.test/new.jpg");
        gallery = (await JsonAsync(await admin.GetAsync($"/api/products/{productId}"))).GetProperty("images");
        Assert.Equal("https://images.example.test/new.jpg", Urls(gallery)[0]);
        Assert.Equal(2, gallery.GetArrayLength());

        await JsonAsync(await UpdateAsync(admin, productId, "javascript:alert(1)"), 400);
    }

    [AzureStorageFact]
    public async Task AzureBlobStorage_StoresImagesAndPrivateReceipts()
    {
        var run = Guid.NewGuid().ToString("N")[..12];
        var azure = new PaymentApiFactory();
        azure.Settings["Storage:Provider"] = "AzureBlob";
        azure.Settings["Storage:AzureConnectionString"] = Environment.GetEnvironmentVariable(AzureStorageFactAttribute.Variable)!;
        azure.Settings["Storage:ProductImagesContainer"] = $"test-images-{run}";
        azure.Settings["Storage:ReceiptsContainer"] = $"test-receipts-{run}";
        await azure.InitializeAsync();
        try
        {
            var (_, customer) = await azure.CustomerAsync();
            var productId = (await JsonAsync(await customer.GetAsync("/api/cart"))).GetProperty("items")[0].GetProperty("productId").GetInt32();
            var gallery = await JsonAsync(await AddAsync(azure.Admin(), productId, ("1.png", "image/png", TestReceipts.Png(1)), ("2.png", "image/png", TestReceipts.Png(2))), 201);
            Assert.Equal(TestReceipts.Png(1), await azure.CreateClient().GetByteArrayAsync(Urls(gallery)[0]));
            await JsonAsync(await azure.Admin().DeleteAsync($"/api/products/{productId}/images/{gallery[0].GetProperty("id").GetInt32()}"));
            Assert.Equal(404, (int)(await azure.CreateClient().GetAsync(Urls(gallery)[0])).StatusCode);

            var orderId = await PlaceAsync(customer, PaymentMethods.JazzCash, $"AZ-{run}");
            await JsonAsync(await UploadAsync(customer, orderId, TestReceipts.Png(7)));
            Assert.Equal(TestReceipts.Png(7), await azure.Admin().GetByteArrayAsync($"/api/orders/{orderId}/payment-receipt"));
            Assert.Equal(401, (int)(await azure.CreateClient().GetAsync($"/api/orders/{orderId}/payment-receipt")).StatusCode);
            Assert.False(Directory.Exists(Path.Combine(azure.ContentRoot, "App_Data")));
        }
        finally
        {
            var service = new Azure.Storage.Blobs.BlobServiceClient(Environment.GetEnvironmentVariable(AzureStorageFactAttribute.Variable));
            await service.GetBlobContainerClient($"test-images-{run}").DeleteIfExistsAsync();
            await service.GetBlobContainerClient($"test-receipts-{run}").DeleteIfExistsAsync();
            await azure.CleanUpAsync();
        }
    }

    private static string[] Urls(JsonElement gallery) => gallery.EnumerateArray().Select(i => i.GetProperty("url").GetString()!).ToArray();

    private string[] StoredFiles()
    {
        var folder = Path.Combine(api.ContentRoot, "App_Data", "product-images");
        return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }

    private bool Exists(string url) => StoredFiles().Any(f => Path.GetFileName(f) == url.Split('/')[^1]);

    private async Task<int> NewProductAsync(string? imageUrl = null)
    {
        var category = await JsonAsync(await api.Admin().PostAsJsonAsync("/api/categories", new { name = $"Cat {Guid.NewGuid():N}" }), 201);
        return (await JsonAsync(await api.Admin().PostAsJsonAsync("/api/products", new { name = "Picture test", categoryId = category.GetProperty("id").GetInt32(), price = 10, imageUrl }), 201)).GetProperty("id").GetInt32();
    }

    private static async Task<HttpResponseMessage> UpdateAsync(HttpClient admin, int productId, string imageUrl)
    {
        var product = await JsonAsync(await admin.GetAsync($"/api/products/{productId}"));
        return await admin.PutAsJsonAsync($"/api/products/{productId}", new { name = "Picture test", categoryId = product.GetProperty("categoryId").GetInt32(), price = 10, imageUrl });
    }

    private static async Task UpdateUrlAsync(HttpClient admin, int productId, string imageUrl) => await JsonAsync(await UpdateAsync(admin, productId, imageUrl));

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, int productId, params (string Name, string Type, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, type, bytes) in files) form.Add(Part(bytes, type), "files", name);
        if (files.Length == 0) form.Add(new StringContent("x"), "other");
        return client.PostAsync($"/api/products/{productId}/images", form);
    }

    private static Task<HttpResponseMessage> ReplaceAsync(HttpClient client, int productId, int imageId) =>
        client.PutAsync($"/api/products/{productId}/images/{imageId}", new MultipartFormDataContent { { Part(TestReceipts.Png(9), "image/png"), "file", "new.png" } });

    private static ByteArrayContent Part(byte[] bytes, string type)
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(type);
        return part;
    }
}
