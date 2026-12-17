using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.DTOs;

public class CheckoutRequest : IValidatableObject
{
    [Range(1, int.MaxValue)]
    public int? AddressId { get; set; }

    [MaxLength(60)]
    public string? Label { get; set; }

    [MaxLength(120)]
    public string? FullName { get; set; }

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(250)]
    public string? AddressLine1 { get; set; }

    [MaxLength(250)]
    public string? AddressLine2 { get; set; }

    [MaxLength(100)]
    public string? City { get; set; }

    [MaxLength(100)]
    public string? State { get; set; }

    [MaxLength(30)]
    public string? PostalCode { get; set; }

    [MaxLength(100)]
    public string? Country { get; set; }

    [Range(-90, 90)]
    public double? Latitude { get; set; }

    [Range(-180, 180)]
    public double? Longitude { get; set; }

    public bool SaveAddress { get; set; }

    public int? DeliveryLocationId { get; set; }

    [MaxLength(40)]
    public string? CouponCode { get; set; }

    [MaxLength(20)]
    public string PaymentMethod { get; set; } = Models.PaymentMethods.CashOnDelivery;

    [MaxLength(80)]
    public string? PaymentReference { get; set; }

    public DateTime? PaymentTransferredAt { get; set; }

    /// <summary>Total shown to the customer by the quote endpoint. Checkout is refused if the real total differs.</summary>
    public decimal? ExpectedTotal { get; set; }

    [MaxLength(600)]
    public string? Notes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!AddressId.HasValue)
        {
            if (string.IsNullOrWhiteSpace(FullName)) yield return new ValidationResult("Recipient name is required.", [nameof(FullName)]);
            if (string.IsNullOrWhiteSpace(Phone)) yield return new ValidationResult("Phone number is required.", [nameof(Phone)]);
            if (string.IsNullOrWhiteSpace(AddressLine1)) yield return new ValidationResult("Street address is required.", [nameof(AddressLine1)]);
            if (string.IsNullOrWhiteSpace(City)) yield return new ValidationResult("City is required.", [nameof(City)]);
        }

        if (Latitude.HasValue != Longitude.HasValue)
            yield return new ValidationResult("Latitude and longitude must be provided together.", [nameof(Latitude), nameof(Longitude)]);

        if (Models.PaymentMethods.IsManualTransfer(PaymentMethod))
        {
            if (string.IsNullOrWhiteSpace(PaymentReference))
                yield return new ValidationResult("Transaction reference is required for manual transfers.", [nameof(PaymentReference)]);
            if (!PaymentTransferredAt.HasValue)
                yield return new ValidationResult("Transaction date and time is required for manual transfers.", [nameof(PaymentTransferredAt)]);
        }
    }
}

public class OrderQuoteRequest
{
    [Range(1, int.MaxValue)]
    public int? AddressId { get; set; }

    [MaxLength(100)]
    public string? City { get; set; }

    public int? DeliveryLocationId { get; set; }

    [MaxLength(40)]
    public string? CouponCode { get; set; }
}

public class OrderQuoteDto
{
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public int? DeliveryLocationId { get; set; }
    public string? DeliveryLocationName { get; set; }
    public int? EstimatedDeliveryDays { get; set; }
}

public class SubmitReceiptRequest
{
    public IFormFile? Receipt { get; set; }
    public string? PaymentReference { get; set; }
    public DateTime? PaymentTransferredAt { get; set; }
}

public class OrderItemDto
{
    public int Id { get; set; }
    public int? ProductId { get; set; }
    public int? ProductVariantId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    /// <summary>Current main picture of the product; null once the product is deleted.</summary>
    public string? ImageUrl { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}

public class OrderDto
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public int? UserId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerEmail { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string? PaymentReference { get; set; }
    public DateTime? PaymentSubmittedAt { get; set; }
    public DateTime? PaymentVerifiedAt { get; set; }
    public DateTime? PaymentRejectedAt { get; set; }
    public DateTime? PaymentCollectedAt { get; set; }
    public string? PaymentVerifiedByName { get; set; }
    public string? PaymentRejectionReason { get; set; }
    public bool HasPaymentReceipt { get; set; }
    public string? PaymentReceiptOriginalName { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string? CouponCode { get; set; }
    public int? DeliveryLocationId { get; set; }
    public string? DeliveryLocationName { get; set; }
    public string ShippingFullName { get; set; } = string.Empty;
    public string ShippingPhone { get; set; } = string.Empty;
    public string ShippingAddressLine1 { get; set; } = string.Empty;
    public string? ShippingAddressLine2 { get; set; }
    public string ShippingCity { get; set; } = string.Empty;
    public string? ShippingState { get; set; }
    public string? ShippingPostalCode { get; set; }
    public string ShippingCountry { get; set; } = string.Empty;
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string? Notes { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<OrderItemDto> Items { get; set; } = new();
}

public class OrderSummaryDto
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public string PaymentStatus { get; set; } = string.Empty;
    public string? PaymentRejectionReason { get; set; }
    public bool HasPaymentReceipt { get; set; }
    public decimal TotalAmount { get; set; }
    public int ItemCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class UpdateOrderStatusRequest
{
    [Required]
    public string Status { get; set; } = string.Empty;
}

public class CancelOrderRequest
{
    [MaxLength(600)]
    public string? Reason { get; set; }
}

public class OrderQuery
{
    public string? Search { get; set; }
    public string? Status { get; set; }
    public int? UserId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
}

public class PaymentSettingsDto
{
    public List<ManualPaymentMethodDto> Methods { get; set; } = new();
}

public class ManualPaymentMethodDto
{
    public string PaymentMethod { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public bool IsConfigured { get; set; }
    public string? AccountHolderName { get; set; }
    public string? AccountNumber { get; set; }
    public string? Instructions { get; set; }
}

public class UpdatePaymentSettingRequest
{
    [Required]
    [MaxLength(30)]
    public string PaymentMethod { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    [MaxLength(120)]
    public string? AccountHolderName { get; set; }
    [MaxLength(80)]
    public string? AccountNumber { get; set; }
    [MaxLength(1000)]
    public string? Instructions { get; set; }
}

public class VerifyPaymentRequest
{
    [MaxLength(600)]
    public string? Notes { get; set; }
}

public class RejectPaymentRequest
{
    [Required]
    [MaxLength(600)]
    public string Reason { get; set; } = string.Empty;
}