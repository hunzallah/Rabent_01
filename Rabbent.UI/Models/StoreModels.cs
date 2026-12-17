using System.ComponentModel.DataAnnotations;

namespace Rabbent.UI.Models;

public sealed class PageResult<T>
{
    public List<T> Items { get; set; } = [];
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}

public class ProductCard
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public decimal Price { get; set; }
    public decimal? DiscountPrice { get; set; }
    public decimal EffectivePrice { get; set; }
    public string? ImageUrl { get; set; }
    public bool InStock { get; set; }
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
}

public sealed class ProductDetails : ProductCard
{
    public string? Description { get; set; }
    public List<ProductOption> Variants { get; set; } = [];
    public List<ProductPicture> Images { get; set; } = [];
}

public sealed class ProductOption
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public int StockQuantity { get; set; }
    public int LowStockThreshold { get; set; }
    public bool InStock { get; set; }
}

public sealed class ReviewCard
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string? Comment { get; set; }
    public bool IsApproved { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ReviewRequestData
{
    [Range(1, int.MaxValue)] public int ProductId { get; set; }
    [Range(1, 5)] public int Rating { get; set; } = 5;
    [MaxLength(1200)] public string? Comment { get; set; }
}

public sealed class CartData
{
    public List<CartLine> Items { get; set; } = [];
    public int TotalItems { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal Total { get; set; }
}

public sealed class CartLine
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int ProductVariantId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public int StockAvailable { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class AddCartLine
{
    public int ProductVariantId { get; set; }
    public int Quantity { get; set; } = 1;
}

public sealed class SetCartQuantity
{
    public int Quantity { get; set; }
}

public sealed class WishlistProduct
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? ImageUrl { get; set; }
    public decimal EffectivePrice { get; set; }
    public bool InStock { get; set; }
}

public class OrderCard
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

public sealed class CategoryOption
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class ProductSearch
{
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public string? SortBy { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 12;
}

public sealed class AddressData
{
    public int Id { get; set; }
    public string Label { get; set; } = "Home";
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string Country { get; set; } = "Pakistan";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool IsDefault { get; set; }
}

public sealed class AddressRequestData
{
    public string Label { get; set; } = "Home";
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string Country { get; set; } = "Pakistan";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool IsDefault { get; set; }
}

public sealed class DeliveryChoice
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public decimal DeliveryFee { get; set; }
    public int EstimatedDeliveryDays { get; set; }
}

public sealed class CheckoutData
{
    public int? AddressId { get; set; }
    [MaxLength(120)] public string? FullName { get; set; }
    [MaxLength(30)] public string? Phone { get; set; }
    [MaxLength(250)] public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    [MaxLength(100)] public string? City { get; set; }
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string? Country { get; set; } = "Pakistan";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public bool SaveAddress { get; set; }
    public int? DeliveryLocationId { get; set; }
    public string? CouponCode { get; set; }
    public string PaymentMethod { get; set; } = "COD";
    public string? PaymentReference { get; set; }
    public DateTime? PaymentTransferredAt { get; set; }
    public decimal? ExpectedTotal { get; set; }
    public string? Notes { get; set; }
}

public sealed class OrderDetails : OrderCard
{
    public string? PaymentReference { get; set; }
    public DateTime? PaymentSubmittedAt { get; set; }
    public DateTime? PaymentVerifiedAt { get; set; }
    public DateTime? PaymentRejectedAt { get; set; }
    public string? PaymentVerifiedByName { get; set; }
    public DateTime? PaymentCollectedAt { get; set; }
    public string? PaymentReceiptOriginalName { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public string ShippingFullName { get; set; } = string.Empty;
    public string ShippingPhone { get; set; } = string.Empty;
    public string ShippingAddressLine1 { get; set; } = string.Empty;
    public string? ShippingAddressLine2 { get; set; }
    public string ShippingCity { get; set; } = string.Empty;
    public string ShippingCountry { get; set; } = string.Empty;
    public string? DeliveryLocationName { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public List<OrderLine> Items { get; set; } = [];
}

public sealed class CancelOrderData
{
    [MaxLength(600)] public string? Reason { get; set; }
}

public sealed class OrderLine
{
    public int? ProductId { get; set; }
    public string? ImageUrl { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class CouponCheck
{
    public bool IsValid { get; set; }
    public string Message { get; set; } = string.Empty;
    public decimal DiscountAmount { get; set; }
    public decimal FinalAmount { get; set; }
}

public sealed class ManualPaymentMethod
{
    public string PaymentMethod { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public bool IsConfigured { get; set; }
    public string? AccountHolderName { get; set; }
    public string? AccountNumber { get; set; }
    public string? Instructions { get; set; }
}

public sealed class PaymentSettingsData
{
    public List<ManualPaymentMethod> Methods { get; set; } = [];
}

public sealed class AdminDashboardData
{
    public int TotalCustomers { get; set; }
    public int TotalProducts { get; set; }
    public int TotalCategories { get; set; }
    public int TotalOrders { get; set; }
    public int PendingOrders { get; set; }
    public int DeliveredOrders { get; set; }
    public int CancelledOrders { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TodayRevenue { get; set; }
    public decimal MonthRevenue { get; set; }
    public decimal AverageOrderValue { get; set; }
    public int LowStockVariants { get; set; }
    public List<OrderCard> RecentOrders { get; set; } = [];
}
