namespace Rabbent.Api.Models;

public class Inventory
{
    public int Id { get; set; }

    public int ProductVariantId { get; set; }
    public ProductVariant? ProductVariant { get; set; }

    public int Quantity { get; set; }
    public int LowStockThreshold { get; set; } = 5;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
