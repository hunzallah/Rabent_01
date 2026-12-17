using Rabbent.Api.Helpers;
using Rabbent.Api.Models;

namespace Rabbent.Api.Services;

public class OrderFactory : IOrderFactory
{
    public Order CreateOrder(
        User user,
        string orderNumber,
        Address? address,
        string fullName,
        string phone,
        string line1,
        string? line2,
        string city,
        string? state,
        string? postalCode,
        string country,
        double? latitude,
        double? longitude,
        DeliveryLocation? location,
        Coupon? coupon,
        decimal subtotal,
        decimal deliveryFee,
        decimal discountAmount,
        string paymentMethod,
        string paymentStatus,
        string? paymentReference,
        DateTime? paymentSubmittedAt,
        string? notes)
    {
        return new Order
        {
            OrderNumber = orderNumber,
            UserId = user.Id,
            CustomerName = user.FullName,
            CustomerEmail = user.Email,
            AddressId = address?.Id,
            ShippingFullName = fullName,
            ShippingPhone = phone,
            ShippingAddressLine1 = line1,
            ShippingAddressLine2 = line2,
            ShippingCity = city,
            ShippingState = state,
            ShippingPostalCode = postalCode,
            ShippingCountry = country,
            Latitude = latitude,
            Longitude = longitude,
            DeliveryLocationId = location?.Id,
            DeliveryLocationName = location?.Name,
            CouponId = coupon?.Id,
            CouponCode = coupon?.Code,
            Subtotal = subtotal,
            DeliveryFee = deliveryFee,
            DiscountAmount = discountAmount,
            TotalAmount = subtotal + deliveryFee - discountAmount,
            PaymentMethod = paymentMethod,
            PaymentStatus = paymentStatus,
            PaymentReference = paymentReference,
            PaymentReferenceKey = paymentReference is not null && PaymentMethods.IsManualTransfer(paymentMethod)
                ? PaymentRules.ReferenceKey(paymentMethod, paymentReference)
                : null,
            PaymentSubmittedAt = paymentSubmittedAt,
            Notes = notes,
            Status = OrderStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
    }

    public OrderItem CreateOrderItem(Order order, Product product, ProductVariant variant, decimal unitPrice, int quantity)
    {
        return new OrderItem
        {
            Order = order,
            ProductId = product.Id,
            ProductVariantId = variant.Id,
            ProductName = product.Name,
            Size = variant.Size,
            Color = variant.Color,
            Sku = variant.Sku,
            UnitPrice = unitPrice,
            Quantity = quantity,
            LineTotal = unitPrice * quantity
        };
    }
}
