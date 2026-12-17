using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.DTOs;

public class AddWishlistRequest
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }
}

public class WishlistItemDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public decimal Price { get; set; }
    public decimal? DiscountPrice { get; set; }
    public decimal EffectivePrice { get; set; }
    public bool InStock { get; set; }
    public DateTime CreatedAt { get; set; }
}
