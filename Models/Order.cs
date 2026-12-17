using System.ComponentModel.DataAnnotations;

namespace Rabbent.Api.Models;

public class Order
{
    public int Id { get; set; }

    [MaxLength(40)]
    public string OrderNumber { get; set; } = string.Empty;

    public int? UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(120)]
    public string CustomerName { get; set; } = string.Empty;

    [MaxLength(160)]
    public string CustomerEmail { get; set; } = string.Empty;

    public int? AddressId { get; set; }
    public Address? Address { get; set; }

    public int? DeliveryLocationId { get; set; }
    public DeliveryLocation? DeliveryLocation { get; set; }

    [MaxLength(120)]
    public string ShippingFullName { get; set; } = string.Empty;

    [MaxLength(30)]
    public string ShippingPhone { get; set; } = string.Empty;

    [MaxLength(250)]
    public string ShippingAddressLine1 { get; set; } = string.Empty;

    [MaxLength(250)]
    public string? ShippingAddressLine2 { get; set; }

    [MaxLength(100)]
    public string ShippingCity { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? ShippingState { get; set; }

    [MaxLength(30)]
    public string? ShippingPostalCode { get; set; }

    [MaxLength(100)]
    public string ShippingCountry { get; set; } = "Pakistan";

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    public int? CouponId { get; set; }
    public Coupon? Coupon { get; set; }

    [MaxLength(40)]
    public string? CouponCode { get; set; }

    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }

    [MaxLength(20)]
    public string PaymentMethod { get; set; } = PaymentMethods.CashOnDelivery;

    [MaxLength(30)]
    public string PaymentStatus { get; set; } = PaymentStatuses.AwaitingCollection;

    [MaxLength(80)]
    public string? PaymentReference { get; set; }

    public DateTime? PaymentSubmittedAt { get; set; }
    public DateTime? PaymentVerifiedAt { get; set; }
    public DateTime? PaymentRejectedAt { get; set; }

    public int? PaymentVerifiedByUserId { get; set; }
    public User? PaymentVerifiedByUser { get; set; }

    [MaxLength(120)]
    public string? PaymentVerifiedByName { get; set; }

    [MaxLength(600)]
    public string? PaymentRejectionReason { get; set; }

    [MaxLength(260)]
    public string? PaymentReceiptPath { get; set; }

    [MaxLength(120)]
    public string? PaymentReceiptContentType { get; set; }

    [MaxLength(160)]
    public string? PaymentReceiptOriginalName { get; set; }

    public long? PaymentReceiptSizeBytes { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    [MaxLength(600)]
    public string? Notes { get; set; }

    [MaxLength(600)]
    public string? CancellationReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
}
