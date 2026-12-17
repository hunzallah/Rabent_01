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
[Route("api/inventory")]
[Authorize(Roles = Roles.Admin)]
public class InventoryController : ControllerBase
{
    private readonly AppDbContext _db;

    public InventoryController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] bool lowStockOnly = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Inventories
            .AsNoTracking()
            .Include(i => i.ProductVariant)
            .ThenInclude(v => v!.Product)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(i =>
                i.ProductVariant!.Sku.Contains(term) ||
                i.ProductVariant.Product!.Name.Contains(term) ||
                i.ProductVariant.Size.Contains(term) ||
                i.ProductVariant.Color.Contains(term));
        }

        if (lowStockOnly)
        {
            query = query.Where(i => i.Quantity <= i.LowStockThreshold);
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderBy(i => i.Quantity)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<InventoryDto>.Create(items.Select(DtoMapper.ToDto).ToList(), total, page, pageSize));
    }

    [HttpGet("variant/{variantId:int}")]
    public async Task<IActionResult> GetByVariant(int variantId)
    {
        var inventory = await _db.Inventories
            .AsNoTracking()
            .Include(i => i.ProductVariant)
            .ThenInclude(v => v!.Product)
            .FirstOrDefaultAsync(i => i.ProductVariantId == variantId);

        if (inventory == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Inventory record not found for this variant.");
        }

        return Ok(DtoMapper.ToDto(inventory));
    }

    [HttpPut("variant/{variantId:int}")]
    public async Task<IActionResult> Update(int variantId, [FromBody] InventoryUpdateRequest request)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var inventory = await _db.Inventories
            .Include(i => i.ProductVariant)
            .ThenInclude(v => v!.Product)
            .FirstOrDefaultAsync(i => i.ProductVariantId == variantId);

        if (inventory == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Inventory record not found for this variant.");
        }

        inventory.Quantity = request.Quantity;
        inventory.LowStockThreshold = request.LowStockThreshold;
        inventory.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(DtoMapper.ToDto(inventory));
    }

    [HttpPost("variant/{variantId:int}/adjust")]
    public async Task<IActionResult> Adjust(int variantId, [FromBody] InventoryAdjustRequest request)
    {
        if (request.Adjustment == 0)
            throw new ApiException(StatusCodes.Status400BadRequest, "Inventory adjustment must not be zero.");

        var updated = await _db.Inventories
            .Where(inventory => inventory.ProductVariantId == variantId && inventory.Quantity + request.Adjustment >= 0)
            .ExecuteUpdateAsync(update => update
                .SetProperty(inventory => inventory.Quantity, inventory => inventory.Quantity + request.Adjustment)
                .SetProperty(inventory => inventory.UpdatedAt, DateTime.UtcNow));
        if (updated == 0)
        {
            if (!await _db.Inventories.AnyAsync(inventory => inventory.ProductVariantId == variantId))
                throw new ApiException(StatusCodes.Status404NotFound, "Inventory record not found for this variant.");
            throw new ApiException(StatusCodes.Status409Conflict, "Inventory changed or the adjustment would make stock negative.");
        }

        var inventory = await _db.Inventories
            .AsNoTracking().Include(i => i.ProductVariant).ThenInclude(v => v!.Product)
            .FirstAsync(i => i.ProductVariantId == variantId);
        return Ok(DtoMapper.ToDto(inventory));
    }
}
