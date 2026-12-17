using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;
using Rabbent.Api.Services.Storage;

namespace Rabbent.Api.Controllers;

/// <summary>Product gallery management for admins, and public delivery of the uploaded pictures.</summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
public class ProductImagesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IProductImageService _images;
    private readonly IFileStorage _storage;

    public ProductImagesController(AppDbContext db, IProductImageService images, IFileStorage storage)
    {
        _db = db;
        _images = images;
        _storage = storage;
    }

    [HttpPost("api/products/{productId:int}/images")]
    [Consumes("multipart/form-data")]
    [EnableRateLimiting("Uploads")]
    [RequestSizeLimit(52 * 1024 * 1024)] // Ten 5 MB images plus multipart overhead; each file is checked separately.
    public async Task<IActionResult> Add(int productId, [FromForm] AddProductImagesRequest request)
    {
        await _images.AddAsync(productId, request.Files);
        return StatusCode(StatusCodes.Status201Created, await GalleryAsync(productId));
    }

    [HttpPut("api/products/{productId:int}/images/{imageId:int}")]
    [Consumes("multipart/form-data")]
    [EnableRateLimiting("Uploads")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Replace(int productId, int imageId, [FromForm] ReplaceProductImageRequest request)
    {
        await _images.ReplaceAsync(productId, imageId, request.File);
        return Ok(await GalleryAsync(productId));
    }

    [HttpPut("api/products/{productId:int}/images/{imageId:int}/primary")]
    public async Task<IActionResult> SetPrimary(int productId, int imageId)
    {
        await _images.SetPrimaryAsync(productId, imageId);
        return Ok(await GalleryAsync(productId));
    }

    [HttpDelete("api/products/{productId:int}/images/{imageId:int}")]
    public async Task<IActionResult> Delete(int productId, int imageId)
    {
        await _images.DeleteAsync(productId, imageId);
        return Ok(await GalleryAsync(productId));
    }

    [HttpGet("media/products/{name}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(string name, CancellationToken cancellationToken)
    {
        if (ProductImageService.StoredNameFrom(ProductImageService.UrlPrefix + name) is null) return NotFound();
        var stream = await _storage.OpenReadAsync(StorageArea.ProductImages, name, cancellationToken);
        if (stream is null) return NotFound();

        // Names are random and never reused, so browsers and a CDN may keep the picture for good.
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(stream, Path.GetExtension(name) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" });
    }

    private async Task<List<ProductImageDto>> GalleryAsync(int productId)
    {
        var product = await _db.Products.AsNoTracking().Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId)
            ?? throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        return DtoMapper.ToImageDtos(product);
    }
}
