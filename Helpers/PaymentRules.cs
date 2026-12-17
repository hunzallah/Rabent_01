using System.Linq.Expressions;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;

namespace Rabbent.Api.Helpers;

public static class PaymentRules
{
    public const int MaxReferenceLength = 80;
    public const string ReferenceIndexName = "IX_Orders_PaymentReferenceKey";
    public const string DuplicateReferenceMessage =
        "This transaction reference has already been submitted. Please use a different reference or contact support.";

    /// <summary>Money the store has actually received: verified transfers and collected cash on live orders.</summary>
    public static readonly Expression<Func<Order, bool>> IsReceived = order =>
        order.Status != OrderStatus.Cancelled &&
        (order.PaymentStatus == PaymentStatuses.Verified || order.PaymentStatus == PaymentStatuses.Collected);

    public static string CleanReference(string? reference)
    {
        var clean = reference?.Trim() ?? string.Empty;
        if (clean.Length == 0) throw Invalid("Transaction reference is required.");
        if (clean.Length > MaxReferenceLength) throw Invalid($"Transaction reference is too long (max {MaxReferenceLength} characters).");
        if (clean.Any(char.IsControl) || !clean.Any(char.IsAsciiLetterOrDigit)) throw Invalid("Transaction reference is not valid.");
        return clean;
    }

    /// <summary>
    /// Value protected by the unique index. Case, spaces and punctuation are ignored, so "TXN-12 3" and
    /// "txn123" count as the same transfer.
    /// </summary>
    public static string ReferenceKey(string paymentMethod, string reference) =>
        $"{paymentMethod.ToUpperInvariant()}:{new string(reference.Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant()}";

    public static bool IsConfigured(PaymentSetting setting) =>
        !string.IsNullOrWhiteSpace(setting.AccountHolderName) && !string.IsNullOrWhiteSpace(setting.AccountNumber);

    public static bool IsAvailable(PaymentSetting setting) => setting.IsEnabled && IsConfigured(setting);

    public static OrderPaymentAudit Audit(Order order, int? actorUserId, string actorName, string action, string? oldStatus, string? notes) => new()
    {
        OrderId = order.Id,
        ActorUserId = actorUserId,
        ActorName = actorName.Length > 120 ? actorName[..120] : actorName,
        Action = action,
        OldPaymentStatus = oldStatus,
        NewPaymentStatus = order.PaymentStatus,
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
    };

    private static ApiException Invalid(string message) => new(StatusCodes.Status400BadRequest, message);
}
