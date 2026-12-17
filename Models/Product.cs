using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

public class Product
{
    public int Id { get; set; }

    [MaxLength(180)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string? Description { get; set; }

    [MaxLength(120)]
    public string? Brand { get; set; }

    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    public decimal Price { get; set; }
    public decimal? DiscountPrice { get; set; }

    [MaxLength(500)]
    public string? ImageUrl { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public ICollection<ProductVariant> Variants { get; set; } = new List<ProductVariant>();
    public ICollection<ProductImage> Images { get; set; } = new List<ProductImage>();
    public ICollection<Review> Reviews { get; set; } = new List<Review>();
}
