using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    public int? ProductId { get; set; }
    public Product? Product { get; set; }

    public int? ProductVariantId { get; set; }
    public ProductVariant? ProductVariant { get; set; }

    [MaxLength(180)]
    public string ProductName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string Size { get; set; } = string.Empty;

    [MaxLength(40)]
    public string Color { get; set; } = string.Empty;

    [MaxLength(80)]
    public string Sku { get; set; } = string.Empty;

    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}
