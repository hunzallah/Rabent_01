namespace Rabbent.Api.Models;

public enum DiscountType
{
    Percentage = 1,
    Fixed = 2
}

public enum OrderStatus
{
    Pending = 1,
    Confirmed = 2,
    Processing = 3,
    Shipped = 4,
    Delivered = 5,
    Cancelled = 6
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";
}

public static class PaymentMethods
{
    public const string CashOnDelivery = "COD";
    public const string JazzCash = "JazzCash";
    public const string Easypaisa = "Easypaisa";

    public static readonly IReadOnlyList<string> All = [CashOnDelivery, JazzCash, Easypaisa];

    public static bool IsManualTransfer(string? method) =>
        string.Equals(method, JazzCash, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(method, Easypaisa, StringComparison.OrdinalIgnoreCase);

    public static string? Normalize(string? method)
    {
        if (string.IsNullOrWhiteSpace(method)) return CashOnDelivery;
        var trimmed = method.Trim();
        if (trimmed.Equals(CashOnDelivery, StringComparison.OrdinalIgnoreCase) || trimmed.Equals("CashOnDelivery", StringComparison.OrdinalIgnoreCase)) return CashOnDelivery;
        if (trimmed.Equals(JazzCash, StringComparison.OrdinalIgnoreCase)) return JazzCash;
        if (trimmed.Equals(Easypaisa, StringComparison.OrdinalIgnoreCase)) return Easypaisa;
        return null;
    }
}

public static class PaymentStatuses
{
    /// <summary>COD: cash is due on delivery.</summary>
    public const string AwaitingCollection = "AwaitingCollection";
    /// <summary>COD: the order was delivered and the cash collected.</summary>
    public const string Collected = "Collected";
    /// <summary>Manual transfer: the order exists but no receipt has been stored yet.</summary>
    public const string AwaitingReceipt = "AwaitingReceipt";
    /// <summary>Manual transfer: a receipt is stored and waits for an administrator.</summary>
    public const string AwaitingVerification = "AwaitingVerification";
    public const string Verified = "Verified";
    public const string Rejected = "Rejected";
    /// <summary>The order was cancelled before any payment was confirmed.</summary>
    public const string Cancelled = "Cancelled";
}
