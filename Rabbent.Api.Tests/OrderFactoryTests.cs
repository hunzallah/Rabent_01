using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Tests;

public sealed class OrderFactoryTests
{
    [Fact]
    public void CreateOrder_BuildsPendingOrderWithComputedTotal()
    {
        var factory = new OrderFactory();
        var user = new User { Id = 7, FullName = "A Customer", Email = "a@example.test" };
        var address = new Address { Id = 3 };
        var location = new DeliveryLocation { Id = 2, DeliveryFee = 250 };
        var coupon = new Coupon { Id = 9, Code = "SAVE10" };

        var order = factory.CreateOrder(
            user,
            "RBN-TEST-1",
            address,
            "A Customer",
            "03001234567",
            "Line 1",
            "Apt 2",
            "Lahore",
            "Punjab",
            "54000",
            "Pakistan",
            31.5,
            74.3,
            location,
            coupon,
            subtotal: 2000m,
            deliveryFee: 250m,
            discountAmount: 200m,
            paymentMethod: PaymentMethods.CashOnDelivery,
            paymentStatus: PaymentStatuses.AwaitingCollection,
            paymentReference: null,
            paymentSubmittedAt: null,
            notes: "leave at gate");

        Assert.Equal("RBN-TEST-1", order.OrderNumber);
        Assert.Equal(7, order.UserId);
        Assert.Equal(3, order.AddressId);
        Assert.Equal(2, order.DeliveryLocationId);
        Assert.Equal(9, order.CouponId);
        Assert.Equal("SAVE10", order.CouponCode);
        Assert.Equal(2000m, order.Subtotal);
        Assert.Equal(250m, order.DeliveryFee);
        Assert.Equal(200m, order.DiscountAmount);
        Assert.Equal(2050m, order.TotalAmount);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal(PaymentMethods.CashOnDelivery, order.PaymentMethod);
        Assert.Equal(PaymentStatuses.AwaitingCollection, order.PaymentStatus);
        Assert.Null(order.PaymentReference);
        Assert.Equal("leave at gate", order.Notes);
        Assert.Equal("A Customer", order.CustomerName);
        Assert.Equal("a@example.test", order.CustomerEmail);
    }

    [Fact]
    public void CreateOrderItem_CapturesSnapshotAndLineTotal()
    {
        var factory = new OrderFactory();
        var order = new Order { Id = 11 };
        var product = new Product { Id = 5, Name = "Linen Shirt" };
        var variant = new ProductVariant { Id = 8, ProductId = 5, Size = "M", Color = "Blue", Sku = "SKU-1" };

        var item = factory.CreateOrderItem(order, product, variant, unitPrice: 1499.50m, quantity: 2);

        Assert.Same(order, item.Order);
        Assert.Equal(5, item.ProductId);
        Assert.Equal(8, item.ProductVariantId);
        Assert.Equal("Linen Shirt", item.ProductName);
        Assert.Equal("M", item.Size);
        Assert.Equal("Blue", item.Color);
        Assert.Equal("SKU-1", item.Sku);
        Assert.Equal(1499.50m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(2999.00m, item.LineTotal);
    }
}
