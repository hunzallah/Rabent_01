using System.Data;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;

namespace Rabbent.Api.Services;

public interface IOrderService
{
    Task<OrderDto> CheckoutAsync(int userId, CheckoutRequest request);
    Task<OrderDto> CancelOrderAsync(int userId, int orderId, string? reason, bool isAdmin);
    Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus status, string? reason = null);
    Task DeleteOrderAsync(int orderId);
}

public class OrderService : IOrderService
{
    private readonly AppDbContext _db;
    private readonly ICouponService _couponService;
    private readonly IOrderFactory _orderFactory;

    public OrderService(AppDbContext db, ICouponService couponService, IOrderFactory orderFactory)
    {
        _db = db;
        _couponService = couponService;
        _orderFactory = orderFactory;
    }

    public async Task<OrderDto> CheckoutAsync(int userId, CheckoutRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null || !user.IsActive)
        {
            throw new ApiException(StatusCodes.Status401Unauthorized, "The customer account is not active.");
        }

        var paymentMethod = PaymentMethods.Normalize(request.PaymentMethod);
        if (paymentMethod is null)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Selected payment method is not supported. Use COD, JazzCash, or Easypaisa.");
        }

        if (PaymentMethods.IsManualTransfer(paymentMethod))
        {
            var setting = await _db.PaymentSettings.AsNoTracking().FirstOrDefaultAsync(x => x.PaymentMethod == paymentMethod);
            if (setting is null || !setting.IsEnabled || string.IsNullOrWhiteSpace(setting.AccountNumber))
                throw new ApiException(StatusCodes.Status400BadRequest, $"{paymentMethod} is not currently available. Please choose another payment method.");
            if (string.IsNullOrWhiteSpace(request.PaymentReference))
                throw new ApiException(StatusCodes.Status400BadRequest, "Transaction reference is required for manual transfer payments.");
            if (!request.PaymentTransferredAt.HasValue)
                throw new ApiException(StatusCodes.Status400BadRequest, "Transaction date/time is required for manual transfer payments.");
        }

        var paymentStatus = paymentMethod == PaymentMethods.CashOnDelivery
            ? PaymentStatuses.AwaitingCollection
            : PaymentStatuses.AwaitingVerification;
        var paymentReference = string.IsNullOrWhiteSpace(request.PaymentReference) ? null : request.PaymentReference.Trim();
        var paymentSubmittedAt = request.PaymentTransferredAt?.ToUniversalTime();

        if (PaymentMethods.IsManualTransfer(paymentMethod) && paymentReference is not null)
        {
            var duplicate = await _db.Orders.AsNoTracking().AnyAsync(o =>
                o.PaymentMethod == paymentMethod &&
                o.PaymentReference == paymentReference &&
                o.PaymentStatus != PaymentStatuses.Rejected &&
                o.Status != OrderStatus.Cancelled);
            if (duplicate)
                throw new ApiException(StatusCodes.Status409Conflict, "This transaction reference has already been submitted. Please use a different reference or contact support.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var cartItems = await _db.CartItems
                .Include(c => c.ProductVariant)
                .ThenInclude(v => v!.Product)
                .ThenInclude(p => p!.Category)
                .Include(c => c.ProductVariant)
                .ThenInclude(v => v!.Inventory)
                .Where(c => c.UserId == userId)
                .ToListAsync();

            if (cartItems.Count == 0)
            {
                throw new ApiException(StatusCodes.Status400BadRequest, "Your cart is empty.");
            }

            decimal subtotal = 0;
            foreach (var item in cartItems)
            {
                var variant = item.ProductVariant;
                if (variant == null || !variant.IsActive || variant.Product == null || !variant.Product.IsActive || variant.Product.Category?.IsActive != true)
                {
                    throw new ApiException(StatusCodes.Status400BadRequest, "One or more items in your cart are no longer available.");
                }

                var stock = variant.Inventory?.Quantity ?? 0;
                if (item.Quantity > stock)
                {
                    throw new ApiException(StatusCodes.Status400BadRequest,
                        $"Insufficient stock for {variant.Product.Name} ({variant.Size}/{variant.Color}). Available: {stock}.");
                }

                subtotal += DtoMapper.EffectivePrice(variant.Product) * item.Quantity;
            }

            subtotal = Math.Round(subtotal, 2);

            string fullName;
            string phone;
            string addressLine1;
            string? addressLine2;
            string city;
            string? state;
            string? postalCode;
            string country;
            double? latitude;
            double? longitude;
            Address? address = null;

            if (request.AddressId.HasValue)
            {
                address = await _db.Addresses.FirstOrDefaultAsync(a => a.Id == request.AddressId.Value && a.UserId == userId);
                if (address == null)
                {
                    throw new ApiException(StatusCodes.Status404NotFound, "Delivery address not found.");
                }

                fullName = address.FullName;
                phone = address.Phone;
                addressLine1 = address.AddressLine1;
                addressLine2 = address.AddressLine2;
                city = address.City;
                state = address.State;
                postalCode = address.PostalCode;
                country = address.Country;
                latitude = address.Latitude;
                longitude = address.Longitude;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(request.FullName) ||
                    string.IsNullOrWhiteSpace(request.Phone) ||
                    string.IsNullOrWhiteSpace(request.AddressLine1) ||
                    string.IsNullOrWhiteSpace(request.City))
                {
                    throw new ApiException(StatusCodes.Status400BadRequest,
                        "A saved address or complete delivery details (full name, phone, address line 1 and city) are required.");
                }

                fullName = request.FullName.Trim();
                phone = request.Phone.Trim();
                addressLine1 = request.AddressLine1.Trim();
                addressLine2 = request.AddressLine2?.Trim();
                city = request.City.Trim();
                state = request.State?.Trim();
                postalCode = request.PostalCode?.Trim();
                country = string.IsNullOrWhiteSpace(request.Country) ? "Pakistan" : request.Country.Trim();
                latitude = request.Latitude;
                longitude = request.Longitude;

                if (request.SaveAddress)
                {
                    var isDefault = !await _db.Addresses.AnyAsync(a => a.UserId == userId && a.IsDefault);
                    address = new Address
                    {
                        UserId = userId,
                        Label = string.IsNullOrWhiteSpace(request.Label) ? "Home" : request.Label.Trim(),
                        FullName = fullName,
                        Phone = phone,
                        AddressLine1 = addressLine1,
                        AddressLine2 = addressLine2,
                        City = city,
                        State = state,
                        PostalCode = postalCode,
                        Country = country,
                        Latitude = latitude,
                        Longitude = longitude,
                        IsDefault = isDefault
                    };
                    _db.Addresses.Add(address);
                }
            }

            DeliveryLocation? location = null;
            if (request.DeliveryLocationId.HasValue)
            {
                location = await _db.DeliveryLocations
                    .FirstOrDefaultAsync(d => d.Id == request.DeliveryLocationId.Value && d.IsActive);

                if (location == null)
                {
                    throw new ApiException(StatusCodes.Status400BadRequest, "The selected delivery location is not available.");
                }
                if (!string.Equals(location.City.Trim(), city.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw new ApiException(StatusCodes.Status400BadRequest, "The selected delivery area does not match the shipping address city.");
            }
            else
            {
                var locations = await _db.DeliveryLocations.Where(d => d.IsActive).ToListAsync();
                location = locations.FirstOrDefault(d => string.Equals(d.City, city, StringComparison.OrdinalIgnoreCase));
                if (locations.Count > 0 && location is null)
                    throw new ApiException(StatusCodes.Status400BadRequest, "Delivery is not currently available in the address city.");
            }

            Coupon? coupon = null;
            decimal discountAmount = 0;
            if (!string.IsNullOrWhiteSpace(request.CouponCode))
            {
                var couponResult = await _couponService.ValidateAsync(request.CouponCode, subtotal);
                if (!couponResult.IsValid)
                {
                    throw new ApiException(StatusCodes.Status400BadRequest, couponResult.Message);
                }

                coupon = couponResult.Coupon;
                discountAmount = couponResult.DiscountAmount;
            }

            var deliveryFee = location?.DeliveryFee ?? 0;
            var orderNumber = await GenerateOrderNumberAsync();

            var order = _orderFactory.CreateOrder(
                user,
                orderNumber,
                address,
                fullName,
                phone,
                addressLine1,
                addressLine2,
                city,
                state,
                postalCode,
                country,
                latitude,
                longitude,
                location,
                coupon,
                subtotal,
                deliveryFee,
                discountAmount,
                paymentMethod,
                paymentStatus,
                paymentReference,
                paymentSubmittedAt,
                request.Notes);

            foreach (var item in cartItems)
            {
                var variant = item.ProductVariant!;
                var product = variant.Product!;
                var unitPrice = DtoMapper.EffectivePrice(product);

                order.Items.Add(_orderFactory.CreateOrderItem(order, product, variant, unitPrice, item.Quantity));

                var updated = await _db.Inventories
                    .Where(inventory => inventory.ProductVariantId == variant.Id && inventory.Quantity >= item.Quantity)
                    .ExecuteUpdateAsync(update => update
                        .SetProperty(inventory => inventory.Quantity, inventory => inventory.Quantity - item.Quantity)
                        .SetProperty(inventory => inventory.UpdatedAt, DateTime.UtcNow));
                if (updated != 1)
                    throw new ApiException(StatusCodes.Status409Conflict, "Inventory changed while checking out. Review your cart and try again.");
            }

            if (coupon != null)
            {
                coupon.TimesUsed += 1;
            }

            _db.Orders.Add(order);
            _db.CartItems.RemoveRange(cartItems);

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return await GetOrderDtoAsync(order.Id);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<OrderDto> CancelOrderAsync(int userId, int orderId, string? reason, bool isAdmin)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var order = await _db.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
            {
                throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
            }

            if (!isAdmin && order.UserId != userId)
            {
                throw new ApiException(StatusCodes.Status403Forbidden, "You are not allowed to access this order.");
            }

            if (order.Status == OrderStatus.Cancelled)
            {
                throw new ApiException(StatusCodes.Status400BadRequest, "This order is already cancelled.");
            }

            if (!isAdmin && order.Status is not OrderStatus.Pending and not OrderStatus.Confirmed)
            {
                throw new ApiException(StatusCodes.Status400BadRequest, "This order can no longer be cancelled. Please contact support.");
            }

            await RestoreInventoryAsync(order);
            await DecreaseCouponUsageAsync(order);

            order.Status = OrderStatus.Cancelled;
            order.CancellationReason = reason?.Trim();
            order.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return await GetOrderDtoAsync(order.Id);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus status, string? reason = null)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var order = await _db.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
            {
                throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
            }

            if (order.Status == status)
            {
                await transaction.CommitAsync();
                return await GetOrderDtoAsync(order.Id);
            }

            if (!CanTransition(order.Status, status))
            {
                throw new ApiException(StatusCodes.Status409Conflict, $"Order status cannot move from {order.Status} to {status}.");
            }

            if (status == OrderStatus.Cancelled)
            {
                await RestoreInventoryAsync(order);
                await DecreaseCouponUsageAsync(order);
                order.CancellationReason = string.IsNullOrWhiteSpace(reason) ? "Cancelled by admin." : reason.Trim();
            }

            if (status is OrderStatus.Processing or OrderStatus.Shipped or OrderStatus.Delivered)
            {
                if (PaymentMethods.IsManualTransfer(order.PaymentMethod) && order.PaymentStatus != PaymentStatuses.Verified)
                    throw new ApiException(StatusCodes.Status409Conflict, "Manual transfer payment must be verified before this order can move forward.");
            }

            order.Status = status;
            order.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return await GetOrderDtoAsync(order.Id);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task DeleteOrderAsync(int orderId)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var order = await _db.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);

            if (order == null)
            {
                throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
            }

            if (order.Status != OrderStatus.Cancelled)
                throw new ApiException(StatusCodes.Status409Conflict, "Cancel the order before deleting it so inventory and coupon usage are reconciled.");

            _db.Orders.Remove(order);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task RestoreInventoryAsync(Order order)
    {
        foreach (var item in order.Items.Where(i => i.ProductVariantId.HasValue))
        {
            await _db.Inventories
                .Where(inventory => inventory.ProductVariantId == item.ProductVariantId!.Value)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(inventory => inventory.Quantity, inventory => inventory.Quantity + item.Quantity)
                    .SetProperty(inventory => inventory.UpdatedAt, DateTime.UtcNow));
        }
    }

    private async Task DecreaseCouponUsageAsync(Order order)
    {
        if (!order.CouponId.HasValue)
        {
            return;
        }

        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Id == order.CouponId.Value);
        if (coupon != null && coupon.TimesUsed > 0)
        {
            coupon.TimesUsed -= 1;
        }
    }

    private async Task<string> GenerateOrderNumberAsync()
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var candidate = $"RBN-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}";
            var exists = await _db.Orders.AnyAsync(o => o.OrderNumber == candidate);
            if (!exists)
            {
                return candidate;
            }

            await Task.Delay(10);
        }

        throw new ApiException(StatusCodes.Status500InternalServerError, "Could not generate an order number. Please try again.");
    }

    private static bool CanTransition(OrderStatus current, OrderStatus next) => current switch
    {
        OrderStatus.Pending => next is OrderStatus.Confirmed or OrderStatus.Processing or OrderStatus.Cancelled,
        OrderStatus.Confirmed => next is OrderStatus.Processing or OrderStatus.Cancelled,
        OrderStatus.Processing => next is OrderStatus.Shipped or OrderStatus.Cancelled,
        OrderStatus.Shipped => next is OrderStatus.Delivered,
        _ => false
    };

    private async Task<OrderDto> GetOrderDtoAsync(int orderId)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.DeliveryLocation)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        }

        return DtoMapper.ToDto(order);
    }
}

