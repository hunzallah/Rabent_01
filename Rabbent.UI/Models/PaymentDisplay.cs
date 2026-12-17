namespace Rabbent.UI.Models;

/// <summary>Customer-facing wording for payment states, kept in one place so every page says the same thing.</summary>
public static class PaymentDisplay
{
    public static bool IsTransfer(string? method) => method is "JazzCash" or "Easypaisa";

    public static string Label(string? status) => status switch
    {
        "AwaitingCollection" => "Cash due on delivery",
        "Collected" => "Cash collected",
        "AwaitingReceipt" => "Receipt needed",
        "AwaitingVerification" => "Receipt under review",
        "Verified" => "Payment verified",
        "Rejected" => "Payment rejected",
        "Cancelled" => "Not charged",
        _ => status ?? "-"
    };

    public static bool AcceptsReceipt(OrderCard order) =>
        IsTransfer(order.PaymentMethod) && order.Status != "Cancelled" &&
        order.PaymentStatus is "AwaitingReceipt" or "AwaitingVerification" or "Rejected";

    /// <summary>Shows paisa only when present, so a transfer amount is never rounded.</summary>
    public static string Money(decimal amount) => "Rs " + amount.ToString(amount % 1 == 0 ? "N0" : "N2");
}

public sealed class OrderQuoteRequestData
{
    public int? AddressId { get; set; }
    public string? City { get; set; }
    public int? DeliveryLocationId { get; set; }
    public string? CouponCode { get; set; }
}

public sealed class OrderQuote
{
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string? DeliveryLocationName { get; set; }
}
