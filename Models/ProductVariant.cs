using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

public class ProductVariant
{
    public int Id { get; set; }

    public int ProductId { get; set; }
    public Product? Product { get; set; }

    [MaxLength(30)]
    public string Size { get; set; } = string.Empty;

    [MaxLength(40)]
    public string Color { get; set; } = string.Empty;

    [MaxLength(80)]
    public string Sku { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public Inventory? Inventory { get; set; }
    public ICollection<CartItem> CartItems { get; set; } = new List<CartItem>();
    public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
}
