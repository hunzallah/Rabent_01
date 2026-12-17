using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

public class DeliveryLocation
{
    public int Id { get; set; }

    [MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(100)]
    public string City { get; set; } = string.Empty;

    public decimal DeliveryFee { get; set; }

    public int EstimatedDeliveryDays { get; set; } = 3;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}
