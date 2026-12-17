namespace Rabbent.Api.Services;

public interface IOrderFactory
{
    Models.Order CreateOrder(
        Models.User user,
        string orderNumber,
        Models.Address? address,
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
        Models.DeliveryLocation? location,
        Models.Coupon? coupon,
        decimal subtotal,
        decimal deliveryFee,
        decimal discountAmount,
        string paymentMethod,
        string paymentStatus,
        string? paymentReference,
        DateTime? paymentSubmittedAt,
        string? notes);

    Models.OrderItem CreateOrderItem(Models.Order order, Models.Product product, Models.ProductVariant variant, decimal unitPrice, int quantity);
}
