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
    public const string AwaitingCollection = "AwaitingCollection";
    public const string AwaitingVerification = "AwaitingVerification";
    public const string Verified = "Verified";
    public const string Rejected = "Rejected";
}
