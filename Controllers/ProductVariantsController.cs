using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api")]
public class ProductVariantsController : ControllerBase
{
    private readonly AppDbContext _db;

    public ProductVariantsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("variants")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminGetAll([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _db.ProductVariants.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(v => v.Sku.Contains(term) || v.Product!.Name.Contains(term));
        }

        var total = await query.CountAsync();
        var variants = await query.Include(v => v.Product).Include(v => v.Inventory)
            .OrderBy(v => v.Product!.Name).ThenBy(v => v.Sku)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return Ok(PagedResult<ProductVariantDto>.Create(variants.Select(DtoMapper.ToDto).ToList(), total, page, pageSize));
    }

    [HttpGet("products/{productId:int}/variants")]
    [AllowAnonymous]
    public async Task<IActionResult> GetByProduct(int productId)
    {
        var product = await _db.Products.AsNoTracking().Include(p => p.Category).FirstOrDefaultAsync(p => p.Id == productId);
        if (product is null || (!User.IsInRole(Roles.Admin) && (!product.IsActive || product.Category?.IsActive != true)))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        var query = _db.ProductVariants
            .AsNoTracking()
            .Include(v => v.Inventory)
            .Where(v => v.ProductId == productId);

        if (!User.IsInRole(Roles.Admin))
        {
            query = query.Where(v => v.IsActive);
        }

        var variants = await query.OrderBy(v => v.Size).ThenBy(v => v.Color).ToListAsync();
        return Ok(variants.Select(DtoMapper.ToDto).ToList());
    }

    [HttpPost("products/{productId:int}/variants")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create(int productId, [FromBody] ProductVariantRequest request)
    {
        if (!await _db.Products.AnyAsync(p => p.Id == productId))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        var sku = request.Sku.Trim().ToUpperInvariant();
        if (await _db.ProductVariants.AnyAsync(v => v.Sku == sku))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "A product variant with this SKU already exists.");
        }

        var variant = new ProductVariant
        {
            ProductId = productId,
            Size = request.Size.Trim(),
            Color = request.Color.Trim(),
            Sku = sku,
            IsActive = request.IsActive,
            Inventory = new Inventory
            {
                Quantity = request.StockQuantity,
                LowStockThreshold = request.LowStockThreshold
            }
        };

        _db.ProductVariants.Add(variant);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, DtoMapper.ToDto(variant));
    }

    [HttpPut("variants/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Update(int id, [FromBody] ProductVariantRequest request)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var variant = await _db.ProductVariants
            .Include(v => v.Inventory)
            .FirstOrDefaultAsync(v => v.Id == id);

        if (variant == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product variant not found.");
        }

        var sku = request.Sku.Trim().ToUpperInvariant();
        if (await _db.ProductVariants.AnyAsync(v => v.Sku == sku && v.Id != id))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "A product variant with this SKU already exists.");
        }

        variant.Size = request.Size.Trim();
        variant.Color = request.Color.Trim();
        variant.Sku = sku;
        variant.IsActive = request.IsActive;

        if (variant.Inventory == null)
        {
            variant.Inventory = new Inventory { ProductVariantId = variant.Id };
        }

        variant.Inventory.Quantity = request.StockQuantity;
        variant.Inventory.LowStockThreshold = request.LowStockThreshold;
        variant.Inventory.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(DtoMapper.ToDto(variant));
    }

    [HttpDelete("variants/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var variant = await _db.ProductVariants.FirstOrDefaultAsync(v => v.Id == id);
        if (variant == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product variant not found.");
        }

        var orderItems = await _db.OrderItems.Where(i => i.ProductVariantId == id).ToListAsync();
        foreach (var orderItem in orderItems)
        {
            orderItem.ProductVariantId = null;
        }

        _db.ProductVariants.Remove(variant);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
