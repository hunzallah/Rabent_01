using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

/// <summary>
/// One picture in a product gallery. The main picture is the one whose Url equals <see cref="Product.ImageUrl"/>.
/// </summary>
public class ProductImage
{
    public int Id { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    /// <summary>An external address, or /media/products/{name} for an uploaded file.</summary>
    [MaxLength(500)]
    public string Url { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
