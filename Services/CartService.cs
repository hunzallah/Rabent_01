using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;

namespace Rabbent.Api.Services;

public interface ICartService
{
    Task<CartDto> GetCartAsync(int userId, int? deliveryLocationId);
    Task<CartDto> AddItemAsync(int userId, AddCartItemRequest request);
    Task<CartDto> UpdateItemAsync(int userId, int cartItemId, UpdateCartItemRequest request);
    Task<CartDto> RemoveItemAsync(int userId, int cartItemId);
    Task<CartDto> ClearAsync(int userId);
}

public class CartService : ICartService
{
    private readonly AppDbContext _db;

    public CartService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<CartDto> GetCartAsync(int userId, int? deliveryLocationId)
    {
        var items = await _db.CartItems
            .AsNoTracking()
            .Include(c => c.ProductVariant)
            .ThenInclude(v => v!.Product)
            .Include(c => c.ProductVariant)
            .ThenInclude(v => v!.Inventory)
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.CreatedAt)
            .ToListAsync();

        DeliveryLocation? location = null;
        if (deliveryLocationId.HasValue)
        {
            location = await _db.DeliveryLocations
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == deliveryLocationId.Value && d.IsActive);

            if (location == null)
            {
                throw new ApiException(StatusCodes.Status404NotFound, "Delivery location not found.");
            }
        }

        var itemDtos = items.Select(DtoMapper.ToDto).ToList();
        var subtotal = itemDtos.Sum(i => i.LineTotal);
        var deliveryFee = location?.DeliveryFee ?? 0;

        return new CartDto
        {
            Items = itemDtos,
            TotalItems = itemDtos.Sum(i => i.Quantity),
            Subtotal = Math.Round(subtotal, 2),
            DeliveryFee = deliveryFee,
            Total = Math.Round(subtotal + deliveryFee, 2),
            DeliveryLocationId = location?.Id,
            DeliveryLocationName = location?.Name
        };
    }

    public async Task<CartDto> AddItemAsync(int userId, AddCartItemRequest request)
    {
        if (request.Quantity <= 0)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Quantity must be at least 1.");
        }

        var variant = await _db.ProductVariants
            .Include(v => v.Product)
            .ThenInclude(p => p!.Category)
            .Include(v => v.Inventory)
            .FirstOrDefaultAsync(v => v.Id == request.ProductVariantId);

        if (variant == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product variant not found.");
        }

        if (!variant.IsActive || variant.Product == null || !variant.Product.IsActive || variant.Product.Category?.IsActive != true)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "This product is not available.");
        }

        var stock = variant.Inventory?.Quantity ?? 0;
        var existing = await _db.CartItems
            .FirstOrDefaultAsync(c => c.UserId == userId && c.ProductVariantId == request.ProductVariantId);
        var newQuantity = (existing?.Quantity ?? 0) + request.Quantity;

        if (newQuantity > stock)
        {
            throw new ApiException(StatusCodes.Status400BadRequest,
                $"Only {stock} item(s) available for {variant.Product.Name} ({variant.Size}/{variant.Color}).");
        }

        if (existing == null)
        {
            _db.CartItems.Add(new CartItem
            {
                UserId = userId,
                ProductVariantId = request.ProductVariantId,
                Quantity = request.Quantity
            });
        }
        else
        {
            existing.Quantity = newQuantity;
        }

        await _db.SaveChangesAsync();
        return await GetCartAsync(userId, null);
    }

    public async Task<CartDto> UpdateItemAsync(int userId, int cartItemId, UpdateCartItemRequest request)
    {
        if (request.Quantity <= 0)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Quantity must be at least 1.");
        }

        var item = await _db.CartItems
            .Include(c => c.ProductVariant)
            .ThenInclude(v => v!.Product)
            .ThenInclude(p => p!.Category)
            .Include(c => c.ProductVariant)
            .ThenInclude(v => v!.Inventory)
            .FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == userId);

        if (item == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Cart item not found.");
        }

        var variant = item.ProductVariant!;
        var stock = variant.Inventory?.Quantity ?? 0;

        if (!variant.IsActive || !variant.Product!.IsActive || variant.Product.Category?.IsActive != true)
            throw new ApiException(StatusCodes.Status400BadRequest, "This product is no longer available.");

        if (request.Quantity > stock)
        {
            throw new ApiException(StatusCodes.Status400BadRequest,
                $"Only {stock} item(s) available for {variant.Product!.Name} ({variant.Size}/{variant.Color}).");
        }

        item.Quantity = request.Quantity;
        await _db.SaveChangesAsync();
        return await GetCartAsync(userId, null);
    }

    public async Task<CartDto> RemoveItemAsync(int userId, int cartItemId)
    {
        var item = await _db.CartItems.FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == userId);
        if (item == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Cart item not found.");
        }

        _db.CartItems.Remove(item);
        await _db.SaveChangesAsync();
        return await GetCartAsync(userId, null);
    }

    public async Task<CartDto> ClearAsync(int userId)
    {
        var items = await _db.CartItems.Where(c => c.UserId == userId).ToListAsync();
        if (items.Count > 0)
        {
            _db.CartItems.RemoveRange(items);
            await _db.SaveChangesAsync();
        }

        return await GetCartAsync(userId, null);
    }
}
