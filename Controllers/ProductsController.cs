using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IProductImageService _images;

    public ProductsController(AppDbContext db, IProductImageService images)
    {
        _db = db;
        _images = images;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetAll([FromQuery] ProductQuery query)
    {
        var isAdmin = User.IsInRole(Roles.Admin);

        var productsQuery = _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .ThenInclude(v => v.Inventory)
            .Include(p => p.Reviews)
            .AsQueryable();

        if (!isAdmin)
        {
            productsQuery = productsQuery.Where(p => p.IsActive && p.Category!.IsActive);
        }
        else if (query.IsActive.HasValue)
        {
            productsQuery = productsQuery.Where(p => p.IsActive == query.IsActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            productsQuery = productsQuery.Where(p =>
                p.Name.Contains(term) ||
                (p.Description != null && p.Description.Contains(term)) ||
                (p.Brand != null && p.Brand.Contains(term)));
        }

        if (query.CategoryId.HasValue)
        {
            productsQuery = productsQuery.Where(p => p.CategoryId == query.CategoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Size))
        {
            var size = query.Size.Trim();
            productsQuery = productsQuery.Where(p => p.Variants.Any(v => v.IsActive && v.Size == size));
        }

        if (!string.IsNullOrWhiteSpace(query.Color))
        {
            var color = query.Color.Trim();
            productsQuery = productsQuery.Where(p => p.Variants.Any(v => v.IsActive && v.Color == color));
        }

        if (query.MinPrice.HasValue)
        {
            productsQuery = productsQuery.Where(p => (p.DiscountPrice ?? p.Price) >= query.MinPrice.Value);
        }

        if (query.MaxPrice.HasValue)
        {
            productsQuery = productsQuery.Where(p => (p.DiscountPrice ?? p.Price) <= query.MaxPrice.Value);
        }

        productsQuery = query.SortBy?.ToLowerInvariant() switch
        {
            "price_asc" => productsQuery.OrderBy(p => p.DiscountPrice ?? p.Price),
            "price_desc" => productsQuery.OrderByDescending(p => p.DiscountPrice ?? p.Price),
            "name" => productsQuery.OrderBy(p => p.Name),
            "oldest" => productsQuery.OrderBy(p => p.CreatedAt),
            _ => productsQuery.OrderByDescending(p => p.CreatedAt)
        };

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, isAdmin ? 200 : 50); // Admin pickers list the whole catalogue.
        var total = await productsQuery.CountAsync();
        var products = await productsQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var items = products.Select(DtoMapper.ToListItemDto).ToList();
        return Ok(PagedResult<ProductListItemDto>.Create(items, total, page, pageSize));
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetById(int id)
    {
        var product = await _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .ThenInclude(v => v.Inventory)
            .Include(p => p.Reviews)
            .ThenInclude(r => r.User)
            .Include(p => p.Images)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null || (!User.IsInRole(Roles.Admin) && (!product.IsActive || product.Category?.IsActive != true)))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        return Ok(DtoMapper.ToDto(product));
    }

    [HttpGet("{id:int}/availability")]
    [AllowAnonymous]
    public async Task<IActionResult> GetAvailability(int id)
    {
        var product = await _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .ThenInclude(v => v.Inventory)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null || (!User.IsInRole(Roles.Admin) && (!product.IsActive || product.Category?.IsActive != true)))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        var variants = product.Variants.Select(v => new
        {
            v.Id,
            v.Size,
            v.Color,
            v.Sku,
            v.IsActive,
            StockQuantity = v.Inventory?.Quantity ?? 0,
            InStock = v.IsActive && (v.Inventory?.Quantity ?? 0) > 0
        }).ToList();

        return Ok(new
        {
            product.Id,
            product.Name,
            product.IsActive,
            TotalStock = DtoMapper.TotalStock(product),
            InStock = DtoMapper.TotalStock(product) > 0,
            Variants = variants
        });
    }

    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create([FromBody] ProductRequest request)
    {
        if (request.DiscountPrice.HasValue && request.DiscountPrice.Value > request.Price)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Discount price cannot be greater than the regular price.");
        }

        if (!await _db.Categories.AnyAsync(c => c.Id == request.CategoryId))
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "The selected category does not exist.");
        }

        var variants = new List<ProductVariant>();
        if (request.Variants != null && request.Variants.Count > 0)
        {
            var skus = request.Variants.Select(v => v.Sku.Trim().ToUpperInvariant()).ToList();
            if (skus.Count != skus.Distinct().Count())
            {
                throw new ApiException(StatusCodes.Status409Conflict, "Duplicate SKUs are not allowed in the variant list.");
            }

            var existingSku = await _db.ProductVariants.AnyAsync(v => skus.Contains(v.Sku));
            if (existingSku)
            {
                throw new ApiException(StatusCodes.Status409Conflict, "One or more SKUs already exist.");
            }

            variants = request.Variants.Select(v => new ProductVariant
            {
                Size = v.Size.Trim(),
                Color = v.Color.Trim(),
                Sku = v.Sku.Trim().ToUpperInvariant(),
                IsActive = v.IsActive,
                Inventory = new Inventory
                {
                    Quantity = v.StockQuantity,
                    LowStockThreshold = v.LowStockThreshold
                }
            }).ToList();
        }

        var product = new Product
        {
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            Brand = request.Brand?.Trim(),
            CategoryId = request.CategoryId,
            Price = request.Price,
            DiscountPrice = request.DiscountPrice,
            IsActive = request.IsActive,
            Variants = variants
        };
        ProductImageService.ApplyPrimaryUrl(product, request.ImageUrl);

        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        var created = await LoadProductAsync(product.Id);
        return CreatedAtAction(nameof(GetById), new { id = product.Id }, DtoMapper.ToDto(created!));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Update(int id, [FromBody] ProductRequest request)
    {
        var product = await _db.Products
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .ThenInclude(v => v.Inventory)
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        if (request.DiscountPrice.HasValue && request.DiscountPrice.Value > request.Price)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Discount price cannot be greater than the regular price.");
        }

        if (!await _db.Categories.AnyAsync(c => c.Id == request.CategoryId))
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "The selected category does not exist.");
        }

        product.Name = request.Name.Trim();
        product.Description = request.Description?.Trim();
        product.Brand = request.Brand?.Trim();
        product.CategoryId = request.CategoryId;
        product.Price = request.Price;
        product.DiscountPrice = request.DiscountPrice;
        ProductImageService.ApplyPrimaryUrl(product, request.ImageUrl);
        product.IsActive = request.IsActive;
        product.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();

        var updated = await LoadProductAsync(product.Id);
        return Ok(DtoMapper.ToDto(updated!));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var product = await _db.Products
            .Include(p => p.Variants)
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        var variantIds = product.Variants.Select(v => v.Id).ToList();
        var orderItems = await _db.OrderItems
            .Where(i => i.ProductId == id || (i.ProductVariantId.HasValue && variantIds.Contains(i.ProductVariantId.Value)))
            .ToListAsync();

        foreach (var orderItem in orderItems)
        {
            orderItem.ProductId = null;
            orderItem.ProductVariantId = null;
        }

        var imageUrls = product.Images.Select(i => i.Url).Append(product.ImageUrl).ToList();
        _db.Products.Remove(product);
        await _db.SaveChangesAsync();
        await _images.RemoveUnusedFilesAsync(imageUrls);

        return NoContent();
    }

    private async Task<Product?> LoadProductAsync(int id)
    {
        return await _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Variants)
            .ThenInclude(v => v.Inventory)
            .Include(p => p.Reviews)
            .Include(p => p.Images)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);
    }
}
