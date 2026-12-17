using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services.Storage;

namespace Rabbent.Api.Services;

public interface IProductImageService
{
    Task AddAsync(int productId, IReadOnlyList<IFormFile> files);
    Task ReplaceAsync(int productId, int imageId, IFormFile? file);
    Task SetPrimaryAsync(int productId, int imageId);
    Task DeleteAsync(int productId, int imageId);
    Task RemoveUnusedFilesAsync(IEnumerable<string?> urls);
}

public sealed partial class ProductImageService : IProductImageService
{
    public const int MaxImagesPerProduct = 10;
    public const string UrlPrefix = "/media/products/";

    private readonly AppDbContext _db;
    private readonly IFileStorage _storage;
    private readonly ILogger<ProductImageService> _logger;

    public ProductImageService(AppDbContext db, IFileStorage storage, ILogger<ProductImageService> logger)
    {
        _db = db;
        _storage = storage;
        _logger = logger;
    }

    [GeneratedRegex(@"^[0-9a-f]{32}\.(jpg|png|webp)\z")]
    private static partial Regex StoredName();

    /// <summary>The storage name behind an uploaded image address, or null for an external address.</summary>
    public static string? StoredNameFrom(string? url)
    {
        if (url is null || !url.StartsWith(UrlPrefix, StringComparison.Ordinal)) return null;
        var name = url[UrlPrefix.Length..];
        return StoredName().IsMatch(name) ? name : null;
    }

    /// <summary>
    /// Applies a main image address typed by an admin. Replacing an external address replaces that gallery entry;
    /// uploaded pictures always stay in the gallery until they are deleted there.
    /// </summary>
    public static void ApplyPrimaryUrl(Product product, string? url)
    {
        var next = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (next == product.ImageUrl) return;
        if (next is not null && !IsAllowedUrl(next))
            throw new ApiException(StatusCodes.Status400BadRequest, "The image URL must start with https://, http://, or / for a file on this site.");

        TrackPrimary(product);
        var current = product.Images.FirstOrDefault(i => i.Url == product.ImageUrl);
        if (current is not null && StoredNameFrom(current.Url) is null) product.Images.Remove(current);
        if (next is not null && product.Images.All(i => i.Url != next))
        {
            if (product.Images.Count >= MaxImagesPerProduct) throw TooMany();
            product.Images.Add(new ProductImage { Url = next, SortOrder = NextSortOrder(product) });
        }

        product.ImageUrl = next ?? FirstUrl(product);
    }

    public async Task AddAsync(int productId, IReadOnlyList<IFormFile> files)
    {
        if (files.Count == 0) throw new ApiException(StatusCodes.Status400BadRequest, "Choose at least one image.");
        var product = await LoadAsync(productId);
        if (product.Images.Count + files.Count > MaxImagesPerProduct) throw TooMany();

        var checkedFiles = new List<(IFormFile File, ValidatedUpload Upload)>();
        foreach (var file in files)
            checkedFiles.Add((file, await UploadFileValidator.ValidateAsync(file, "image", allowPdf: false)));

        await StoreThenSaveAsync(checkedFiles, urls =>
        {
            foreach (var url in urls)
                product.Images.Add(new ProductImage { Url = url, SortOrder = NextSortOrder(product) });
            product.ImageUrl ??= urls[0];
            product.UpdatedAt = DateTime.UtcNow;
        });
    }

    public async Task ReplaceAsync(int productId, int imageId, IFormFile? file)
    {
        var product = await LoadAsync(productId);
        var image = Find(product, imageId);
        var upload = await UploadFileValidator.ValidateAsync(file, "image", allowPdf: false);
        var previous = image.Url;

        await StoreThenSaveAsync([(file!, upload)], urls =>
        {
            if (product.ImageUrl == previous) product.ImageUrl = urls[0];
            image.Url = urls[0];
            product.UpdatedAt = DateTime.UtcNow;
        });
        await RemoveUnusedFilesAsync([previous]);
    }

    public async Task SetPrimaryAsync(int productId, int imageId)
    {
        var product = await LoadAsync(productId);
        product.ImageUrl = Find(product, imageId).Url;
        product.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int productId, int imageId)
    {
        var product = await LoadAsync(productId);
        var image = Find(product, imageId);
        product.Images.Remove(image);
        if (product.ImageUrl == image.Url) product.ImageUrl = FirstUrl(product);
        product.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await RemoveUnusedFilesAsync([image.Url]);
    }

    /// <summary>Deletes uploaded files that nothing in the catalogue shows any more. Call it after saving.</summary>
    public async Task RemoveUnusedFilesAsync(IEnumerable<string?> urls)
    {
        foreach (var url in urls.Distinct())
        {
            if (StoredNameFrom(url) is not { } name) continue;
            var used = await _db.ProductImages.AnyAsync(i => i.Url == url)
                || await _db.Products.AnyAsync(p => p.ImageUrl == url)
                || await _db.Categories.AnyAsync(c => c.ImageUrl == url)
                || await _db.Banners.AnyAsync(b => b.ImageUrl == url);
            if (!used) await TryDeleteAsync(name);
        }
    }

    private async Task StoreThenSaveAsync(List<(IFormFile File, ValidatedUpload Upload)> files, Action<List<string>> apply)
    {
        var stored = new List<string>();
        try
        {
            foreach (var (file, upload) in files)
            {
                var name = $"{Guid.NewGuid():N}{upload.Extension}";
                await using var content = file.OpenReadStream();
                stored.Add(name);
                await _storage.SaveAsync(StorageArea.ProductImages, name, content, upload.ContentType);
            }

            apply(stored.Select(name => UrlPrefix + name).ToList());
            await _db.SaveChangesAsync();
        }
        catch
        {
            foreach (var name in stored) await TryDeleteAsync(name);
            throw;
        }
    }

    private async Task TryDeleteAsync(string name)
    {
        // A leftover file is harmless; failing to remove one must not fail a saved change.
        try { await _storage.DeleteAsync(StorageArea.ProductImages, name); }
        catch (Exception ex) { _logger.LogWarning(ex, "Product image file {Name} could not be deleted.", name); }
    }

    private async Task<Product> LoadAsync(int productId)
    {
        var product = await _db.Products.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId)
            ?? throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        TrackPrimary(product);
        return product;
    }

    /// <summary>Products created before galleries existed only have ImageUrl; give that picture a gallery entry.</summary>
    private static void TrackPrimary(Product product)
    {
        if (string.IsNullOrWhiteSpace(product.ImageUrl)) product.ImageUrl = null;
        else if (product.Images.All(i => i.Url != product.ImageUrl))
            product.Images.Add(new ProductImage { Url = product.ImageUrl, SortOrder = product.Images.Select(i => i.SortOrder).DefaultIfEmpty(1).Min() - 1 });
    }

    /// <summary>Id 0 stands for a main picture that has no gallery entry in the database yet.</summary>
    private static ProductImage Find(Product product, int imageId) =>
        product.Images.FirstOrDefault(i => imageId == 0 ? i.Url == product.ImageUrl : i.Id == imageId)
        ?? throw new ApiException(StatusCodes.Status404NotFound, "Image not found.");

    private static int NextSortOrder(Product product) => product.Images.Select(i => i.SortOrder).DefaultIfEmpty(-1).Max() + 1;

    private static string? FirstUrl(Product product) => product.Images.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).FirstOrDefault()?.Url;

    private static bool IsAllowedUrl(string url) =>
        (url.StartsWith('/') && !url.StartsWith("//", StringComparison.Ordinal))
        || (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp));

    private static ApiException TooMany() => new(StatusCodes.Status400BadRequest, $"A product can have at most {MaxImagesPerProduct} images.");
}
