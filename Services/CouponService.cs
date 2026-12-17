using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.Models;

namespace Rabbent.Api.Services;

public class CouponValidationResult
{
    public bool IsValid { get; set; }
    public string Message { get; set; } = string.Empty;
    public Coupon? Coupon { get; set; }
    public decimal DiscountAmount { get; set; }
}

public interface ICouponService
{
    Task<CouponValidationResult> ValidateAsync(string code, decimal orderAmount);
}

public class CouponService : ICouponService
{
    private readonly AppDbContext _db;

    public CouponService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<CouponValidationResult> ValidateAsync(string code, decimal orderAmount)
    {
        var normalized = code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return Invalid("Coupon code is required.");
        }

        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Code == normalized);
        if (coupon == null)
        {
            return Invalid("Coupon code not found.");
        }

        return Validate(coupon, orderAmount);
    }

    public static CouponValidationResult Validate(Coupon coupon, decimal orderAmount)
    {
        var now = DateTime.UtcNow;

        if (!coupon.IsActive)
        {
            return Invalid("This coupon is not active.");
        }

        if (now < coupon.StartsAt)
        {
            return Invalid("This coupon is not active yet.");
        }

        if (now > coupon.ExpiresAt)
        {
            return Invalid("This coupon has expired.");
        }

        if (coupon.UsageLimit.HasValue && coupon.TimesUsed >= coupon.UsageLimit.Value)
        {
            return Invalid("This coupon has reached its usage limit.");
        }

        if (orderAmount < coupon.MinOrderAmount)
        {
            return Invalid($"A minimum order amount of {coupon.MinOrderAmount:0.00} is required for this coupon.");
        }

        decimal discount = coupon.DiscountType == DiscountType.Percentage
            ? orderAmount * coupon.DiscountValue / 100m
            : coupon.DiscountValue;

        if (coupon.DiscountType == DiscountType.Percentage && coupon.MaxDiscountAmount.HasValue)
        {
            discount = Math.Min(discount, coupon.MaxDiscountAmount.Value);
        }

        discount = Math.Round(Math.Min(discount, orderAmount), 2, MidpointRounding.AwayFromZero);

        return new CouponValidationResult
        {
            IsValid = true,
            Message = "Coupon applied successfully.",
            Coupon = coupon,
            DiscountAmount = discount
        };
    }

    private static CouponValidationResult Invalid(string message)
    {
        return new CouponValidationResult { IsValid = false, Message = message };
    }
}
