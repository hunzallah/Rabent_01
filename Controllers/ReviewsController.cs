using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/reviews")]
public class ReviewsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public ReviewsController(AppDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet("product/{productId:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetByProduct(int productId, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        if (!await _db.Products.AnyAsync(p => p.Id == productId))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _db.Reviews
            .AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.Product)
            .Where(r => r.ProductId == productId && r.IsApproved);

        var total = await query.CountAsync();
        var reviews = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<ReviewDto>.Create(reviews.Select(DtoMapper.ToDto).ToList(), total, page, pageSize));
    }

    [HttpGet("my")]
    [Authorize]
    public async Task<IActionResult> GetMine([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var userId = _currentUser.GetRequiredUserId();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _db.Reviews
            .AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.Product)
            .Where(r => r.UserId == userId);

        var total = await query.CountAsync();
        var reviews = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<ReviewDto>.Create(reviews.Select(DtoMapper.ToDto).ToList(), total, page, pageSize));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Customer)]
    public async Task<IActionResult> Create([FromBody] CreateReviewRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();

        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == request.ProductId && p.IsActive);
        if (product == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Product not found.");
        }

        var purchased = await _db.OrderItems.AnyAsync(i =>
            i.Order!.UserId == userId &&
            i.Order.Status != OrderStatus.Cancelled &&
            ((i.ProductId.HasValue && i.ProductId.Value == request.ProductId) ||
             (i.ProductVariant != null && i.ProductVariant.ProductId == request.ProductId)));

        if (!purchased)
        {
            throw new ApiException(StatusCodes.Status403Forbidden,
                "Only customers who have purchased this product can review it.");
        }

        if (await _db.Reviews.AnyAsync(r => r.UserId == userId && r.ProductId == request.ProductId))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "You have already reviewed this product.");
        }

        var user = await _db.Users.FindAsync(userId);
        var review = new Review
        {
            UserId = userId,
            ProductId = request.ProductId,
            Rating = request.Rating,
            Comment = request.Comment?.Trim(),
            IsApproved = false,
            CreatedAt = DateTime.UtcNow,
            User = user,
            Product = product
        };

        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, DtoMapper.ToDto(review));
    }

    [HttpPut("{id:int}")]
    [Authorize]
    public async Task<IActionResult> Update(int id, [FromBody] CreateReviewRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        var review = await _db.Reviews
            .Include(r => r.User)
            .Include(r => r.Product)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (review == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Review not found.");
        }

        if (review.UserId != userId)
        {
            throw new ApiException(StatusCodes.Status403Forbidden, "You can only edit your own review.");
        }

        if (review.ProductId != request.ProductId)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "The product cannot be changed for an existing review.");
        }

        review.Rating = request.Rating;
        review.Comment = request.Comment?.Trim();
        review.IsApproved = false;

        await _db.SaveChangesAsync();
        return Ok(DtoMapper.ToDto(review));
    }

    [HttpDelete("{id:int}")]
    [Authorize]
    public async Task<IActionResult> Delete(int id)
    {
        var userId = _currentUser.GetRequiredUserId();
        var review = await _db.Reviews.FirstOrDefaultAsync(r => r.Id == id);
        if (review == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Review not found.");
        }

        if (review.UserId != userId && !User.IsInRole(Roles.Admin))
        {
            throw new ApiException(StatusCodes.Status403Forbidden, "You can only delete your own review.");
        }

        _db.Reviews.Remove(review);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("admin/all")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminGetAll([FromQuery] bool? isApproved, [FromQuery] int? productId,
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Reviews
            .AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.Product)
            .AsQueryable();

        if (isApproved.HasValue)
        {
            query = query.Where(r => r.IsApproved == isApproved.Value);
        }

        if (productId.HasValue)
        {
            query = query.Where(r => r.ProductId == productId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(r =>
                (r.Comment != null && r.Comment.Contains(term)) ||
                r.Product!.Name.Contains(term) ||
                r.User!.FullName.Contains(term));
        }

        var total = await query.CountAsync();
        var reviews = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<ReviewDto>.Create(reviews.Select(DtoMapper.ToDto).ToList(), total, page, pageSize));
    }

    [HttpPut("admin/{id:int}/moderate")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Moderate(int id, [FromBody] ModerateReviewRequest request)
    {
        var review = await _db.Reviews
            .Include(r => r.User)
            .Include(r => r.Product)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (review == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Review not found.");
        }

        review.IsApproved = request.IsApproved;
        await _db.SaveChangesAsync();

        return Ok(DtoMapper.ToDto(review));
    }

    [HttpDelete("admin/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminDelete(int id)
    {
        var review = await _db.Reviews.FirstOrDefaultAsync(r => r.Id == id);
        if (review == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Review not found.");
        }

        _db.Reviews.Remove(review);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
