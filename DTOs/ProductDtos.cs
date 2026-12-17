using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.DTOs;

public class ProductDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public decimal Price { get; set; }
    public decimal? DiscountPrice { get; set; }
    public decimal EffectivePrice { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; }
    public int TotalStock { get; set; }
    public bool InStock { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<ProductVariantDto> Variants { get; set; } = new();
    public List<ProductImageDto> Images { get; set; } = new();
}

public class ProductImageDto
{
    /// <summary>0 for a main picture that only exists as the product's image URL.</summary>
    public int Id { get; set; }
    public string Url { get; set; } = string.Empty;
    public bool IsPrimary { get; set; }
    public bool IsUploaded { get; set; }
}

public class AddProductImagesRequest
{
    public List<IFormFile> Files { get; set; } = [];
}

public class ReplaceProductImageRequest
{
    public IFormFile? File { get; set; }
}

public class ProductListItemDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public decimal Price { get; set; }
    public decimal? DiscountPrice { get; set; }
    public decimal EffectivePrice { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsActive { get; set; }
    public int TotalStock { get; set; }
    public bool InStock { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ProductRequest
{
    [Required, MaxLength(180)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string? Description { get; set; }

    [MaxLength(120)]
    public string? Brand { get; set; }

    [Range(1, int.MaxValue)]
    public int CategoryId { get; set; }

    [Range(0.01, 9999999)]
    public decimal Price { get; set; }

    [Range(0.01, 9999999)]
    public decimal? DiscountPrice { get; set; }

    [MaxLength(500)]
    public string? ImageUrl { get; set; }

    public bool IsActive { get; set; } = true;

    public List<ProductVariantRequest>? Variants { get; set; }
}

public class ProductQuery
{
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public string? Size { get; set; }
    public string? Color { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public bool? IsActive { get; set; }
    public string? SortBy { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 12;
}

public class ProductVariantDto
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string? ProductName { get; set; }
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int StockQuantity { get; set; }
    public int LowStockThreshold { get; set; }
    public bool InStock { get; set; }
}

public class ProductVariantRequest
{
    [Required, MaxLength(30)]
    public string Size { get; set; } = string.Empty;

    [Required, MaxLength(40)]
    public string Color { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string Sku { get; set; } = string.Empty;

    [Range(0, 1000000)]
    public int StockQuantity { get; set; }

    [Range(0, 1000000)]
    public int LowStockThreshold { get; set; } = 5;

    public bool IsActive { get; set; } = true;
}
