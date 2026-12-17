using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

public class PaymentSetting
{
    public int Id { get; set; }

    [MaxLength(30)]
    public string PaymentMethod { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }

    [MaxLength(120)]
    public string? AccountHolderName { get; set; }

    [MaxLength(80)]
    public string? AccountNumber { get; set; }

    [MaxLength(1000)]
    public string? Instructions { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
