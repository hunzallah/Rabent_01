using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.DTOs;

public class CouponDto
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string DiscountType { get; set; } = string.Empty;
    public decimal DiscountValue { get; set; }
    public decimal MinOrderAmount { get; set; }
    public decimal? MaxDiscountAmount { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int? UsageLimit { get; set; }
    public int TimesUsed { get; set; }
    public bool IsActive { get; set; }
    public bool IsExpired { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CouponRequest
{
    [Required, MaxLength(40)]
    public string Code { get; set; } = string.Empty;

    [MaxLength(400)]
    public string? Description { get; set; }

    [Required]
    public string DiscountType { get; set; } = "Percentage";

    [Range(0.01, 1000000)]
    public decimal DiscountValue { get; set; }

    [Range(0, 10000000)]
    public decimal MinOrderAmount { get; set; }

    [Range(0.01, 10000000)]
    public decimal? MaxDiscountAmount { get; set; }

    public DateTime StartsAt { get; set; } = DateTime.UtcNow;

    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(30);

    [Range(1, int.MaxValue)]
    public int? UsageLimit { get; set; }

    public bool IsActive { get; set; } = true;
}

public class ValidateCouponRequest
{
    [Required, MaxLength(40)]
    public string Code { get; set; } = string.Empty;

    [Range(0, 10000000)]
    public decimal OrderAmount { get; set; }
}

public class CouponValidationDto
{
    public bool IsValid { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Code { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal OrderAmount { get; set; }
    public decimal FinalAmount { get; set; }
}
