using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.DTOs;

public class DeliveryLocationDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public decimal DeliveryFee { get; set; }
    public int EstimatedDeliveryDays { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class DeliveryLocationRequest
{
    [Required, MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string City { get; set; } = string.Empty;

    [Range(0, 100000)]
    public decimal DeliveryFee { get; set; }

    [Range(0, 60)]
    public int EstimatedDeliveryDays { get; set; } = 3;

    public bool IsActive { get; set; } = true;
}
