using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.DTOs;

public class InventoryDto
{
    public int Id { get; set; }
    public int ProductVariantId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public int LowStockThreshold { get; set; }
    public bool IsLowStock { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class InventoryUpdateRequest
{
    [Range(0, 1000000)]
    public int Quantity { get; set; }

    [Range(0, 1000000)]
    public int LowStockThreshold { get; set; } = 5;
}

public class InventoryAdjustRequest
{
    [Range(-1000000, 1000000)]
    public int Adjustment { get; set; }
}
