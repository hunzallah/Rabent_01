using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;

namespace Rabbent.Api.Services;

public class PaymentService : IPaymentService
{
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "application/pdf"
    };
    private const long MaxReceiptBytes = 5 * 1024 * 1024;

    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;

    public PaymentService(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    public async Task<PaymentSettingsDto> GetPublicSettingsAsync()
    {
        var settings = await EnsureSettingsAsync();
        return new PaymentSettingsDto
        {
            Methods = settings
                .Where(s => s.PaymentMethod != PaymentMethods.CashOnDelivery)
                .Select(ToPublicDto)
                .ToList()
        };
    }

    public async Task<PaymentSettingsDto> GetAdminSettingsAsync()
    {
        var settings = await EnsureSettingsAsync();
        return new PaymentSettingsDto { Methods = settings.Select(ToAdminDto).ToList() };
    }

    public async Task<ManualPaymentMethodDto> UpdateSettingAsync(UpdatePaymentSettingRequest request)
    {
        var method = PaymentMethods.Normalize(request.PaymentMethod);
        if (method is null || !PaymentMethods.IsManualTransfer(method))
            throw new ApiException(StatusCodes.Status400BadRequest, "Only JazzCash or Easypaisa settings can be updated.");

        var settings = await EnsureSettingsAsync();
        var setting = settings.First(s => s.PaymentMethod == method);
        if (request.IsEnabled && string.IsNullOrWhiteSpace(request.AccountNumber))
            throw new ApiException(StatusCodes.Status400BadRequest, "Account number is required before enabling a manual payment method.");
        setting.IsEnabled = request.IsEnabled;
        setting.AccountHolderName = string.IsNullOrWhiteSpace(request.AccountHolderName) ? null : request.AccountHolderName.Trim();
        setting.AccountNumber = string.IsNullOrWhiteSpace(request.AccountNumber) ? null : request.AccountNumber.Trim();
        setting.Instructions = string.IsNullOrWhiteSpace(request.Instructions) ? null : request.Instructions.Trim();
        setting.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ToAdminDto(setting);
    }

    public async Task<OrderDto> SubmitReceiptAsync(int userId, int orderId, IFormFile file, string? reference, DateTime? transferredAt)
    {
        if (file is null || file.Length == 0) throw new ApiException(StatusCodes.Status400BadRequest, "A receipt file is required.");
        if (file.Length > MaxReceiptBytes) throw new ApiException(StatusCodes.Status400BadRequest, "Receipt file is too large (max 5 MB).");
        if (!AllowedContentTypes.Contains(file.ContentType)) throw new ApiException(StatusCodes.Status400BadRequest, "Receipt must be a JPG, PNG, WEBP image, or PDF.");

        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId);
        if (order is null) throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        if (!PaymentMethods.IsManualTransfer(order.PaymentMethod)) throw new ApiException(StatusCodes.Status400BadRequest, "Receipt upload is only available for manual transfer payments.");
        if (order.PaymentStatus == PaymentStatuses.Verified) throw new ApiException(StatusCodes.Status409Conflict, "This payment has already been verified.");
        if (order.Status == OrderStatus.Cancelled) throw new ApiException(StatusCodes.Status409Conflict, "Cannot upload a receipt for a cancelled order.");

        var cleanRef = string.IsNullOrWhiteSpace(reference) ? order.PaymentReference : reference.Trim();
        if (string.IsNullOrWhiteSpace(cleanRef)) throw new ApiException(StatusCodes.Status400BadRequest, "Transaction reference is required.");
        if (transferredAt is null && order.PaymentSubmittedAt is null) throw new ApiException(StatusCodes.Status400BadRequest, "Transaction date/time is required.");

        var duplicate = await _db.Orders.AsNoTracking().AnyAsync(o =>
            o.Id != order.Id &&
            o.PaymentMethod == order.PaymentMethod &&
            o.PaymentReference == cleanRef &&
            o.PaymentStatus != PaymentStatuses.Rejected &&
            o.Status != OrderStatus.Cancelled);
        if (duplicate)
            throw new ApiException(StatusCodes.Status409Conflict, "This transaction reference has already been submitted. Please use a different reference or contact support.");

        var uploadsRoot = GetReceiptsRoot();
        Directory.CreateDirectory(uploadsRoot);
        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext)) ext = file.ContentType switch { "image/jpeg" => ".jpg", "image/png" => ".png", "image/webp" => ".webp", "application/pdf" => ".pdf", _ => ".bin" };
        var storedName = $"{order.OrderNumber}-{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(uploadsRoot, storedName);

        await using (var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await file.CopyToAsync(stream);
        }

        // delete old file after new file saved
        if (!string.IsNullOrWhiteSpace(order.PaymentReceiptPath))
        {
            var oldPath = Path.Combine(uploadsRoot, Path.GetFileName(order.PaymentReceiptPath));
            if (File.Exists(oldPath)) File.Delete(oldPath);
        }

        var oldStatus = order.PaymentStatus;
        order.PaymentReference = cleanRef;
        order.PaymentSubmittedAt = transferredAt?.ToUniversalTime() ?? order.PaymentSubmittedAt;
        order.PaymentReceiptPath = storedName;
        order.PaymentReceiptContentType = file.ContentType;
        order.PaymentReceiptOriginalName = Path.GetFileName(file.FileName);
        order.PaymentReceiptSizeBytes = file.Length;
        order.PaymentStatus = PaymentStatuses.AwaitingVerification;
        order.PaymentRejectedAt = null;
        order.PaymentRejectionReason = null;
        order.PaymentVerifiedAt = null;
        order.PaymentVerifiedByUserId = null;
        order.PaymentVerifiedByName = null;
        order.UpdatedAt = DateTime.UtcNow;
        _db.OrderPaymentAudits.Add(new OrderPaymentAudit
        {
            OrderId = order.Id,
            ActorUserId = userId,
            ActorName = order.CustomerName,
            Action = "ReceiptSubmitted",
            OldPaymentStatus = oldStatus,
            NewPaymentStatus = order.PaymentStatus,
            Notes = $"Reference: {order.PaymentReference}"
        });
        await _db.SaveChangesAsync();

        var dto = await _db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.DeliveryLocation).FirstAsync(o => o.Id == order.Id);
        return DtoMapper.ToDto(dto);
    }

    public async Task<(byte[] Content, string ContentType, string FileName)> GetReceiptAsync(int actorUserId, bool isAdmin, int orderId)
    {
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        if (!isAdmin && order.UserId != actorUserId) throw new ApiException(StatusCodes.Status403Forbidden, "You are not allowed to access this receipt.");
        if (string.IsNullOrWhiteSpace(order.PaymentReceiptPath)) throw new ApiException(StatusCodes.Status404NotFound, "No receipt has been uploaded for this order.");
        var fullPath = Path.Combine(GetReceiptsRoot(), Path.GetFileName(order.PaymentReceiptPath));
        if (!File.Exists(fullPath)) throw new ApiException(StatusCodes.Status404NotFound, "Receipt file was not found.");
        var content = await File.ReadAllBytesAsync(fullPath);
        return (content, string.IsNullOrWhiteSpace(order.PaymentReceiptContentType) ? "application/octet-stream" : order.PaymentReceiptContentType, order.PaymentReceiptOriginalName ?? Path.GetFileName(fullPath));
    }

    public async Task<OrderDto> VerifyPaymentAsync(int adminUserId, string adminName, int orderId, string? notes)
    {
        var order = await _db.Orders.Include(o => o.Items).Include(o => o.DeliveryLocation).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        EnsureManualAwaitingReview(order);
        if (string.IsNullOrWhiteSpace(order.PaymentReceiptPath)) throw new ApiException(StatusCodes.Status400BadRequest, "A receipt must be uploaded before verification.");

        var old = order.PaymentStatus;
        order.PaymentStatus = PaymentStatuses.Verified;
        order.PaymentVerifiedAt = DateTime.UtcNow;
        order.PaymentVerifiedByUserId = adminUserId;
        order.PaymentVerifiedByName = adminName;
        order.PaymentRejectedAt = null;
        order.PaymentRejectionReason = null;
        if (order.Status == OrderStatus.Pending)
            order.Status = OrderStatus.Confirmed;
        order.UpdatedAt = DateTime.UtcNow;
        _db.OrderPaymentAudits.Add(MakeAudit(order, adminUserId, adminName, "PaymentVerified", old, order.PaymentStatus, notes));
        await _db.SaveChangesAsync();
        return DtoMapper.ToDto(order);
    }

    public async Task<OrderDto> RejectPaymentAsync(int adminUserId, string adminName, int orderId, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ApiException(StatusCodes.Status400BadRequest, "A rejection reason is required.");
        var order = await _db.Orders.Include(o => o.Items).Include(o => o.DeliveryLocation).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        EnsureManualAwaitingReview(order);

        var old = order.PaymentStatus;
        order.PaymentStatus = PaymentStatuses.Rejected;
        order.PaymentRejectedAt = DateTime.UtcNow;
        order.PaymentRejectionReason = reason.Trim();
        order.PaymentVerifiedAt = null;
        order.PaymentVerifiedByUserId = adminUserId;
        order.PaymentVerifiedByName = adminName;
        order.UpdatedAt = DateTime.UtcNow;
        _db.OrderPaymentAudits.Add(MakeAudit(order, adminUserId, adminName, "PaymentRejected", old, order.PaymentStatus, reason));
        await _db.SaveChangesAsync();
        return DtoMapper.ToDto(order);
    }

    private static void EnsureManualAwaitingReview(Order order)
    {
        if (!PaymentMethods.IsManualTransfer(order.PaymentMethod))
            throw new ApiException(StatusCodes.Status400BadRequest, "Payment verification only applies to JazzCash/Easypaisa manual transfers.");
        if (order.PaymentStatus == PaymentStatuses.Verified)
            throw new ApiException(StatusCodes.Status409Conflict, "This payment is already verified.");
        if (order.Status == OrderStatus.Cancelled)
            throw new ApiException(StatusCodes.Status409Conflict, "Cannot review payment for a cancelled order.");
        if (order.PaymentStatus is not PaymentStatuses.AwaitingVerification and not PaymentStatuses.Rejected)
            throw new ApiException(StatusCodes.Status409Conflict, "This payment is not awaiting verification.");
    }

    private static OrderPaymentAudit MakeAudit(Order order, int adminUserId, string adminName, string action, string oldStatus, string newStatus, string? notes)
        => new()
        {
            OrderId = order.Id,
            ActorUserId = adminUserId,
            ActorName = adminName,
            Action = action,
            OldPaymentStatus = oldStatus,
            NewPaymentStatus = newStatus,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        };

    private async Task<List<PaymentSetting>> EnsureSettingsAsync()
    {
        var settings = await _db.PaymentSettings.OrderBy(x => x.PaymentMethod).ToListAsync();
        var changed = false;
        foreach (var method in new[] { PaymentMethods.CashOnDelivery, PaymentMethods.JazzCash, PaymentMethods.Easypaisa })
        {
            if (settings.Any(s => s.PaymentMethod == method)) continue;
            settings.Add(new PaymentSetting
            {
                PaymentMethod = method,
                IsEnabled = method == PaymentMethods.CashOnDelivery,
                Instructions = method == PaymentMethods.CashOnDelivery ? "Pay with cash when your order is delivered." : "Transfer the exact order total to the account below, then submit the transaction reference and receipt screenshot.",
                UpdatedAt = DateTime.UtcNow
            });
            changed = true;
        }
        if (changed)
        {
            _db.PaymentSettings.AddRange(settings.Where(s => s.Id == 0));
            await _db.SaveChangesAsync();
            settings = await _db.PaymentSettings.OrderBy(x => x.PaymentMethod).ToListAsync();
        }
        return settings;
    }

    private string GetReceiptsRoot()
    {
        var root = Path.Combine(_env.ContentRootPath, "App_Data", "payment-receipts");
        return root;
    }

    private static ManualPaymentMethodDto ToPublicDto(PaymentSetting s) => new()
    {
        PaymentMethod = s.PaymentMethod,
        IsEnabled = s.IsEnabled && !string.IsNullOrWhiteSpace(s.AccountNumber),
        IsConfigured = !string.IsNullOrWhiteSpace(s.AccountNumber),
        AccountHolderName = s.AccountHolderName,
        AccountNumber = s.AccountNumber,
        Instructions = s.Instructions
    };

    private static ManualPaymentMethodDto ToAdminDto(PaymentSetting s) => new()
    {
        PaymentMethod = s.PaymentMethod,
        IsEnabled = s.IsEnabled,
        IsConfigured = !string.IsNullOrWhiteSpace(s.AccountNumber),
        AccountHolderName = s.AccountHolderName,
        AccountNumber = s.AccountNumber,
        Instructions = s.Instructions
    };
}
