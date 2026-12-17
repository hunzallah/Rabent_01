using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/coupons")]
public class CouponsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICouponService _couponService;

    public CouponsController(AppDbContext db, ICouponService couponService)
    {
        _db = db;
        _couponService = couponService;
    }

    [HttpGet("active")]
    [AllowAnonymous]
    public async Task<IActionResult> GetActive()
    {
        var now = DateTime.UtcNow;
        var coupons = await _db.Coupons
            .AsNoTracking()
            .Where(c => c.IsActive && c.StartsAt <= now && c.ExpiresAt >= now &&
                        (!c.UsageLimit.HasValue || c.TimesUsed < c.UsageLimit.Value))
            .OrderBy(c => c.ExpiresAt)
            .ToListAsync();

        return Ok(coupons.Select(DtoMapper.ToDto).ToList());
    }

    [HttpPost("validate")]
    [Authorize]
    [EnableRateLimiting("Coupons")]
    public async Task<IActionResult> Validate([FromBody] ValidateCouponRequest request)
    {
        var result = await _couponService.ValidateAsync(request.Code, request.OrderAmount);
        var discount = result.IsValid ? result.DiscountAmount : 0;

        return Ok(new CouponValidationDto
        {
            IsValid = result.IsValid,
            Message = result.Message,
            Code = result.Coupon?.Code,
            DiscountAmount = discount,
            OrderAmount = request.OrderAmount,
            FinalAmount = Math.Round(Math.Max(0, request.OrderAmount - discount), 2)
        });
    }

    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] bool? isActive,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Coupons.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(c => c.Code.Contains(term) || (c.Description != null && c.Description.Contains(term)));
        }

        if (isActive.HasValue)
        {
            query = query.Where(c => c.IsActive == isActive.Value);
        }

        var total = await query.CountAsync();
        var coupons = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<CouponDto>.Create(coupons.Select(DtoMapper.ToDto).ToList(), total, page, pageSize));
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> GetById(int id)
    {
        var coupon = await _db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (coupon == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Coupon not found.");
        }

        return Ok(DtoMapper.ToDto(coupon));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create([FromBody] CouponRequest request)
    {
        var coupon = await BuildCouponAsync(request);
        coupon.CreatedAt = DateTime.UtcNow;

        _db.Coupons.Add(coupon);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = coupon.Id }, DtoMapper.ToDto(coupon));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Update(int id, [FromBody] CouponRequest request)
    {
        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Id == id);
        if (coupon == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Coupon not found.");
        }

        var updated = await BuildCouponAsync(request, id);
        coupon.Code = updated.Code;
        coupon.Description = updated.Description;
        coupon.DiscountType = updated.DiscountType;
        coupon.DiscountValue = updated.DiscountValue;
        coupon.MinOrderAmount = updated.MinOrderAmount;
        coupon.MaxDiscountAmount = updated.MaxDiscountAmount;
        coupon.StartsAt = updated.StartsAt;
        coupon.ExpiresAt = updated.ExpiresAt;
        coupon.UsageLimit = updated.UsageLimit;
        coupon.IsActive = updated.IsActive;

        await _db.SaveChangesAsync();
        return Ok(DtoMapper.ToDto(coupon));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Id == id);
        if (coupon == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Coupon not found.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var orders = await _db.Orders.Where(o => o.CouponId == id).ToListAsync();
            foreach (var order in orders)
            {
                order.CouponId = null;
            }

            _db.Coupons.Remove(coupon);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return NoContent();
    }

    private async Task<Coupon> BuildCouponAsync(CouponRequest request, int? existingId = null)
    {
        var code = request.Code.Trim().ToUpperInvariant();

        if (await _db.Coupons.AnyAsync(c => c.Code == code && (!existingId.HasValue || c.Id != existingId.Value)))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "A coupon with this code already exists.");
        }

        if (!Enum.TryParse<DiscountType>(request.DiscountType, ignoreCase: true, out var discountType) ||
            !Enum.IsDefined(typeof(DiscountType), discountType))
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Discount type must be either Percentage or Fixed.");
        }

        if (discountType == DiscountType.Percentage && request.DiscountValue > 100)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Percentage discounts cannot exceed 100.");
        }

        if (request.ExpiresAt <= request.StartsAt)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Expiry date must be after the start date.");
        }

        if (request.MaxDiscountAmount.HasValue && discountType == DiscountType.Fixed)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Maximum discount amount only applies to percentage coupons.");
        }

        return new Coupon
        {
            Code = code,
            Description = request.Description?.Trim(),
            DiscountType = discountType,
            DiscountValue = request.DiscountValue,
            MinOrderAmount = request.MinOrderAmount,
            MaxDiscountAmount = request.MaxDiscountAmount,
            StartsAt = request.StartsAt,
            ExpiresAt = request.ExpiresAt,
            UsageLimit = request.UsageLimit,
            IsActive = request.IsActive
        };
    }
}
