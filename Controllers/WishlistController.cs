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
[Route("api/wishlist")]
[Authorize]
public class WishlistController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public WishlistController(AppDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var userId = _currentUser.GetRequiredUserId();

        var items = await _db.WishlistItems
            .AsNoTracking()
            .Include(w => w.Product)
            .ThenInclude(p => p!.Variants)
            .ThenInclude(v => v.Inventory)
            .Where(w => w.UserId == userId)
            .OrderByDescending(w => w.CreatedAt)
            .ToListAsync();

        return Ok(items.Select(DtoMapper.ToDto).ToList());
    }

    [HttpPost]
    public async Task<IActionResult> Add([FromBody] AddWishlistRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();

        var product = await _db.Products
            .Include(p => p.Variants)
            .ThenInclude(v => v.Inventory)
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == request.ProductId);

        if (product == null || !product.IsActive || product.Category?.IsActive != true)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        var exists = await _db.WishlistItems.AnyAsync(w => w.UserId == userId && w.ProductId == request.ProductId);
        if (exists)
        {
            throw new ApiException(StatusCodes.Status409Conflict, "This product is already in your wishlist.");
        }

        var item = new WishlistItem
        {
            UserId = userId,
            ProductId = request.ProductId,
            Product = product
        };

        _db.WishlistItems.Add(item);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, DtoMapper.ToDto(item));
    }

    [HttpDelete("product/{productId:int}")]
    public async Task<IActionResult> Remove(int productId)
    {
        var userId = _currentUser.GetRequiredUserId();
        var item = await _db.WishlistItems.FirstOrDefaultAsync(w => w.UserId == userId && w.ProductId == productId);
        if (item == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Wishlist item not found.");
        }

        _db.WishlistItems.Remove(item);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
