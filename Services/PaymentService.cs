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
    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;

    public PaymentService(AppDbContext db, IWebHostEnvironment env)
    {
        _db = db;
        _env = env;
    }

    public async Task<PaymentSettingsDto> GetPublicSettingsAsync()
    {
        var settings = await LoadSettingsAsync();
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
        var settings = await LoadSettingsAsync();
        return new PaymentSettingsDto { Methods = settings.Select(ToAdminDto).ToList() };
    }

    public async Task<ManualPaymentMethodDto> UpdateSettingAsync(UpdatePaymentSettingRequest request)
    {
        var method = PaymentMethods.Normalize(request.PaymentMethod);
        if (method is null || !PaymentMethods.IsManualTransfer(method))
            throw new ApiException(StatusCodes.Status400BadRequest, "Only JazzCash or Easypaisa settings can be updated.");

        var setting = (await LoadSettingsAsync()).First(s => s.PaymentMethod == method);
        setting.IsEnabled = request.IsEnabled;
        setting.AccountHolderName = Clean(request.AccountHolderName);
        setting.AccountNumber = Clean(request.AccountNumber);
        setting.Instructions = Clean(request.Instructions);
        if (setting.IsEnabled && !PaymentRules.IsConfigured(setting))
            throw new ApiException(StatusCodes.Status400BadRequest, "Account holder name and account number are required before enabling a manual payment method.");
        setting.UpdatedAt = DateTime.UtcNow;
        if (setting.Id == 0) _db.PaymentSettings.Add(setting);
        await _db.SaveChangesAsync();
        return ToAdminDto(setting);
    }

    public async Task<OrderDto> SubmitReceiptAsync(int userId, int orderId, IFormFile? file, string? reference, DateTime? transferredAt)
    {
        var order = await _db.Orders.Include(o => o.Items).Include(o => o.DeliveryLocation)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId);
        if (order is null) throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        if (!PaymentMethods.IsManualTransfer(order.PaymentMethod)) throw new ApiException(StatusCodes.Status400BadRequest, "Receipt upload is only available for manual transfer payments.");
        if (order.Status == OrderStatus.Cancelled) throw new ApiException(StatusCodes.Status409Conflict, "Cannot upload a receipt for a cancelled order.");
        if (order.PaymentStatus == PaymentStatuses.Verified) throw new ApiException(StatusCodes.Status409Conflict, "This payment has already been verified.");
        if (order.PaymentStatus is not (PaymentStatuses.AwaitingReceipt or PaymentStatuses.AwaitingVerification or PaymentStatuses.Rejected))
            throw new ApiException(StatusCodes.Status409Conflict, "This payment no longer accepts a receipt.");

        var receipt = await ReceiptFileValidator.ValidateAsync(file);
        var cleanReference = PaymentRules.CleanReference(string.IsNullOrWhiteSpace(reference) ? order.PaymentReference : reference);
        if (transferredAt is null && order.PaymentSubmittedAt is null) throw new ApiException(StatusCodes.Status400BadRequest, "Transaction date/time is required.");

        var referenceKey = PaymentRules.ReferenceKey(order.PaymentMethod, cleanReference);
        await EnsureReferenceIsFreeAsync(order.Id, referenceKey);

        var uploadsRoot = GetReceiptsRoot();
        Directory.CreateDirectory(uploadsRoot);
        var storedName = $"{order.OrderNumber}-{Guid.NewGuid():N}{receipt.Extension}";
        var newPath = Path.Combine(uploadsRoot, storedName);
        var previousName = order.PaymentReceiptPath;

        try
        {
            await using (var stream = new FileStream(newPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await file!.CopyToAsync(stream);

            var oldStatus = order.PaymentStatus;
            order.PaymentReference = cleanReference;
            order.PaymentReferenceKey = referenceKey;
            order.PaymentSubmittedAt = transferredAt?.ToUniversalTime() ?? order.PaymentSubmittedAt;
            order.PaymentReceiptPath = storedName;
            order.PaymentReceiptContentType = receipt.ContentType;
            order.PaymentReceiptOriginalName = receipt.OriginalName;
            order.PaymentReceiptSizeBytes = file.Length;
            order.PaymentStatus = PaymentStatuses.AwaitingVerification;
            order.PaymentRejectedAt = null;
            order.PaymentRejectionReason = null;
            order.PaymentVerifiedAt = null;
            order.PaymentVerifiedByUserId = null;
            order.PaymentVerifiedByName = null;
            order.UpdatedAt = DateTime.UtcNow;
            _db.OrderPaymentAudits.Add(PaymentRules.Audit(order, userId, order.CustomerName, "ReceiptSubmitted", oldStatus, $"Reference: {cleanReference}"));
            await SavePaymentAsync();
        }
        catch
        {
            // The stored order still points at the previous receipt, so only the unused new file is removed.
            TryDelete(newPath);
            throw;
        }

        // The replacement is committed; only now may the previous file go.
        if (!string.IsNullOrWhiteSpace(previousName))
            TryDelete(Path.Combine(uploadsRoot, Path.GetFileName(previousName)));

        return DtoMapper.ToDto(order);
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
        var order = await LoadForReviewAsync(orderId);
        if (order.PaymentStatus is not (PaymentStatuses.AwaitingVerification or PaymentStatuses.Rejected))
            throw new ApiException(StatusCodes.Status409Conflict, "This payment is not awaiting verification.");
        if (string.IsNullOrWhiteSpace(order.PaymentReceiptPath) || string.IsNullOrWhiteSpace(order.PaymentReference))
            throw new ApiException(StatusCodes.Status400BadRequest, "A receipt must be uploaded before verification.");

        // A rejection released the reference, so approving again has to win it back.
        var referenceKey = PaymentRules.ReferenceKey(order.PaymentMethod, order.PaymentReference);
        await EnsureReferenceIsFreeAsync(order.Id, referenceKey);

        var old = order.PaymentStatus;
        order.PaymentReferenceKey = referenceKey;
        order.PaymentStatus = PaymentStatuses.Verified;
        order.PaymentVerifiedAt = DateTime.UtcNow;
        order.PaymentVerifiedByUserId = adminUserId;
        order.PaymentVerifiedByName = adminName;
        order.PaymentRejectedAt = null;
        order.PaymentRejectionReason = null;
        if (order.Status == OrderStatus.Pending)
            order.Status = OrderStatus.Confirmed;
        order.UpdatedAt = DateTime.UtcNow;
        _db.OrderPaymentAudits.Add(PaymentRules.Audit(order, adminUserId, adminName, "PaymentVerified", old, notes));
        await SavePaymentAsync();
        return DtoMapper.ToDto(order);
    }

    public async Task<OrderDto> RejectPaymentAsync(int adminUserId, string adminName, int orderId, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ApiException(StatusCodes.Status400BadRequest, "A rejection reason is required.");
        var order = await LoadForReviewAsync(orderId);
        if (order.PaymentStatus != PaymentStatuses.AwaitingVerification)
            throw new ApiException(StatusCodes.Status409Conflict, "This payment is not awaiting verification.");

        var old = order.PaymentStatus;
        order.PaymentStatus = PaymentStatuses.Rejected;
        order.PaymentReferenceKey = null;
        order.PaymentRejectedAt = DateTime.UtcNow;
        order.PaymentRejectionReason = reason.Trim();
        order.PaymentVerifiedAt = null;
        order.PaymentVerifiedByUserId = adminUserId;
        order.PaymentVerifiedByName = adminName;
        order.UpdatedAt = DateTime.UtcNow;
        _db.OrderPaymentAudits.Add(PaymentRules.Audit(order, adminUserId, adminName, "PaymentRejected", old, reason));
        await SavePaymentAsync();
        return DtoMapper.ToDto(order);
    }

    private async Task<Order> LoadForReviewAsync(int orderId)
    {
        var order = await _db.Orders.Include(o => o.Items).Include(o => o.DeliveryLocation).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        if (!PaymentMethods.IsManualTransfer(order.PaymentMethod))
            throw new ApiException(StatusCodes.Status400BadRequest, "Payment verification only applies to JazzCash/Easypaisa manual transfers.");
        if (order.Status == OrderStatus.Cancelled)
            throw new ApiException(StatusCodes.Status409Conflict, "Cannot review payment for a cancelled order.");
        if (order.PaymentStatus == PaymentStatuses.Verified)
            throw new ApiException(StatusCodes.Status409Conflict, "This payment is already verified.");
        return order;
    }

    private async Task EnsureReferenceIsFreeAsync(int orderId, string referenceKey)
    {
        if (await _db.Orders.AsNoTracking().AnyAsync(o => o.Id != orderId && o.PaymentReferenceKey == referenceKey))
            throw new ApiException(StatusCodes.Status409Conflict, PaymentRules.DuplicateReferenceMessage);
    }

    /// <summary>Saves one payment change; the row version and unique index refuse any competing change.</summary>
    private async Task SavePaymentAsync()
    {
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ApiException(StatusCodes.Status409Conflict, "This order changed while the payment was being processed. Reload and try again.");
        }
        catch (DbUpdateException ex) when (SqlErrors.IsUniqueViolation(ex, PaymentRules.ReferenceIndexName))
        {
            throw new ApiException(StatusCodes.Status409Conflict, PaymentRules.DuplicateReferenceMessage);
        }
    }

    /// <summary>Stored settings plus unsaved defaults for methods never configured (manual methods start disabled).</summary>
    private async Task<List<PaymentSetting>> LoadSettingsAsync()
    {
        var settings = await _db.PaymentSettings.ToListAsync();
        return PaymentMethods.All.Select(method => settings.FirstOrDefault(s => s.PaymentMethod == method) ?? new PaymentSetting
        {
            PaymentMethod = method,
            IsEnabled = method == PaymentMethods.CashOnDelivery,
            Instructions = method == PaymentMethods.CashOnDelivery ? "Pay with cash when your order is delivered." : "Transfer the exact order total to this account, then submit the transaction reference and receipt screenshot."
        }).ToList();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void TryDelete(string path)
    {
        // A leftover file is harmless; failing to remove one must not fail a committed payment change.
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private string GetReceiptsRoot()
    {
        var root = Path.Combine(_env.ContentRootPath, "App_Data", "payment-receipts");
        return root;
    }

    private static ManualPaymentMethodDto ToPublicDto(PaymentSetting s) => new()
    {
        PaymentMethod = s.PaymentMethod,
        // Account details are published only while the method can actually be used.
        IsEnabled = PaymentRules.IsAvailable(s),
        IsConfigured = PaymentRules.IsConfigured(s),
        AccountHolderName = PaymentRules.IsAvailable(s) ? s.AccountHolderName : null,
        AccountNumber = PaymentRules.IsAvailable(s) ? s.AccountNumber : null,
        Instructions = PaymentRules.IsAvailable(s) ? s.Instructions : null
    };

    private static ManualPaymentMethodDto ToAdminDto(PaymentSetting s) => new()
    {
        PaymentMethod = s.PaymentMethod,
        IsEnabled = s.IsEnabled,
        IsConfigured = PaymentRules.IsConfigured(s),
        AccountHolderName = s.AccountHolderName,
        AccountNumber = s.AccountNumber,
        Instructions = s.Instructions
    };
}
