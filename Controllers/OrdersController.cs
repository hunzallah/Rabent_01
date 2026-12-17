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
[Route("api/orders")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IOrderService _orderService;
    private readonly ICurrentUserService _currentUser;

    private readonly IPaymentService _paymentService;

    public OrdersController(AppDbContext db, IOrderService orderService, ICurrentUserService currentUser, IPaymentService paymentService)
    {
        _db = db;
        _orderService = orderService;
        _currentUser = currentUser;
        _paymentService = paymentService;
    }

    [HttpGet("statuses")]
    [AllowAnonymous]
    public IActionResult GetStatuses()
    {
        return Ok(Enum.GetNames<OrderStatus>());
    }

    [HttpPost("checkout")]
    [EnableRateLimiting("Orders")]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        var order = await _orderService.CheckoutAsync(userId, request);
        return StatusCode(StatusCodes.Status201Created, order);
    }

    [HttpPost("quote")]
    public async Task<IActionResult> Quote([FromBody] OrderQuoteRequest request)
    {
        return Ok(await _orderService.QuoteAsync(_currentUser.GetRequiredUserId(), request));
    }

    [HttpGet]
    public async Task<IActionResult> GetMyOrders([FromQuery] string? status,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var userId = _currentUser.GetRequiredUserId();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.UserId == userId);

        var parsedStatus = ParseStatus(status, allowNull: true);
        if (parsedStatus.HasValue)
        {
            query = query.Where(o => o.Status == parsedStatus.Value);
        }

        var total = await query.CountAsync();
        var orders = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<OrderSummaryDto>.Create(orders.Select(DtoMapper.ToSummaryDto).ToList(), total, page, pageSize));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var userId = _currentUser.GetRequiredUserId();
        var isAdmin = User.IsInRole(Roles.Admin);

        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .Include(o => o.DeliveryLocation)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        }

        if (!isAdmin && order.UserId != userId)
        {
            throw new ApiException(StatusCodes.Status403Forbidden, "You are not allowed to access this order.");
        }

        return Ok(DtoMapper.ToDto(order));
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, [FromBody] CancelOrderRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        var order = await _orderService.CancelOrderAsync(userId, id, request.Reason, isAdmin: false);
        return Ok(order);
    }

    [HttpPost("{id:int}/payment-receipt")]
    [EnableRateLimiting("Uploads")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)] // 5 MB file limit plus multipart overhead; the service enforces the exact limit.
    public async Task<IActionResult> UploadReceipt(int id, [FromForm] SubmitReceiptRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        var order = await _paymentService.SubmitReceiptAsync(userId, id, request.Receipt, request.PaymentReference, request.PaymentTransferredAt);
        return Ok(order);
    }

    [HttpGet("{id:int}/payment-receipt")]
    public async Task<IActionResult> GetReceipt(int id)
    {
        var userId = _currentUser.GetRequiredUserId();
        var isAdmin = User.IsInRole(Roles.Admin);
        var (content, contentType, fileName) = await _paymentService.GetReceiptAsync(userId, isAdmin, id);
        return File(content, contentType, fileName);
    }

    [HttpPost("admin/{id:int}/verify-payment")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> VerifyPayment(int id, [FromBody] VerifyPaymentRequest? request)
    {
        var adminId = _currentUser.GetRequiredUserId();
        var adminName = User.Identity?.Name ?? "Admin";
        var order = await _paymentService.VerifyPaymentAsync(adminId, adminName, id, request?.Notes);
        return Ok(order);
    }

    [HttpPost("admin/{id:int}/reject-payment")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RejectPayment(int id, [FromBody] RejectPaymentRequest request)
    {
        var adminId = _currentUser.GetRequiredUserId();
        var adminName = User.Identity?.Name ?? "Admin";
        var order = await _paymentService.RejectPaymentAsync(adminId, adminName, id, request.Reason);
        return Ok(order);
    }

    [HttpGet("admin/all")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminGetAll([FromQuery] OrderQuery query)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var ordersQuery = _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            ordersQuery = ordersQuery.Where(o =>
                o.OrderNumber.Contains(term) ||
                o.CustomerName.Contains(term) ||
                o.CustomerEmail.Contains(term));
        }

        var status = ParseStatus(query.Status, allowNull: true);
        if (status.HasValue)
        {
            ordersQuery = ordersQuery.Where(o => o.Status == status.Value);
        }

        if (query.UserId.HasValue)
        {
            ordersQuery = ordersQuery.Where(o => o.UserId == query.UserId.Value);
        }

        if (query.From.HasValue)
        {
            ordersQuery = ordersQuery.Where(o => o.CreatedAt >= query.From.Value);
        }

        if (query.To.HasValue)
        {
            ordersQuery = ordersQuery.Where(o => o.CreatedAt <= query.To.Value);
        }

        var total = await ordersQuery.CountAsync();
        var orders = await ordersQuery
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<OrderSummaryDto>.Create(orders.Select(DtoMapper.ToSummaryDto).ToList(), total, page, pageSize));
    }

    [HttpGet("admin/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminGetById(int id)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .Include(o => o.DeliveryLocation)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        }

        return Ok(DtoMapper.ToDto(order));
    }

    [HttpPut("admin/{id:int}/status")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminUpdateStatus(int id, [FromBody] UpdateOrderStatusRequest request)
    {
        var status = ParseStatus(request.Status, allowNull: false)!.Value;
        var order = await _orderService.UpdateStatusAsync(id, status,
            actorUserId: _currentUser.GetRequiredUserId(), actorName: User.Identity?.Name);
        return Ok(order);
    }

    [HttpDelete("admin/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminDelete(int id)
    {
        await _orderService.DeleteOrderAsync(id);
        return NoContent();
    }

    private static OrderStatus? ParseStatus(string? status, bool allowNull)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            if (allowNull)
            {
                return null;
            }

            throw new ApiException(StatusCodes.Status400BadRequest, "Order status is required.");
        }

        if (!Enum.TryParse<OrderStatus>(status.Trim(), ignoreCase: true, out var parsed) ||
            !Enum.IsDefined(typeof(OrderStatus), parsed))
        {
            throw new ApiException(StatusCodes.Status400BadRequest,
                $"Invalid order status. Valid values: {string.Join(", ", Enum.GetNames<OrderStatus>())}.");
        }

        return parsed;
    }
}
