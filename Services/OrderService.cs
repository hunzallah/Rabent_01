using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;

namespace Rabbent.Api.Services;

public interface IOrderService
{
    Task<OrderQuoteDto> QuoteAsync(int userId, OrderQuoteRequest request);
    Task<OrderDto> CheckoutAsync(int userId, CheckoutRequest request);
    Task<OrderDto> CancelOrderAsync(int userId, int orderId, string? reason, bool isAdmin);
    Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus status, string? reason = null, int? actorUserId = null, string? actorName = null);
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

    public async Task<OrderQuoteDto> QuoteAsync(int userId, OrderQuoteRequest request)
    {
        var subtotal = PriceCart(await LoadCartAsync(userId));

        var city = request.City?.Trim();
        if (request.AddressId.HasValue)
        {
            city = await _db.Addresses.AsNoTracking()
                .Where(a => a.Id == request.AddressId.Value && a.UserId == userId)
                .Select(a => a.City)
                .FirstOrDefaultAsync()
                ?? throw new ApiException(StatusCodes.Status404NotFound, "Delivery address not found.");
        }

        if (string.IsNullOrWhiteSpace(city))
            throw new ApiException(StatusCodes.Status400BadRequest, "Enter the delivery city to see the total.");

        var location = await ResolveDeliveryLocationAsync(request.DeliveryLocationId, city);
        var (_, discount) = await ResolveCouponAsync(request.CouponCode, subtotal);
        var deliveryFee = location.DeliveryFee;

        return new OrderQuoteDto
        {
            Subtotal = subtotal,
            DeliveryFee = deliveryFee,
            DiscountAmount = discount,
            TotalAmount = subtotal + deliveryFee - discount,
            DeliveryLocationId = location.Id,
            DeliveryLocationName = location.Name,
            EstimatedDeliveryDays = location.EstimatedDeliveryDays
        };
    }

    public async Task<OrderDto> CheckoutAsync(int userId, CheckoutRequest request)
    {
        // Simultaneous checkouts can deadlock on the serializable range locks. SQL Server has fully rolled
        // back the losing attempt, so it is safe to run it again from the start.
        const int maxAttempts = 4;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await CheckoutOnceAsync(userId, request);
            }
            catch (Exception ex) when (SqlErrors.IsUniqueViolation(ex, PaymentRules.ReferenceIndexName))
            {
                throw new ApiException(StatusCodes.Status409Conflict, PaymentRules.DuplicateReferenceMessage);
            }
            catch (Exception ex) when (attempt < maxAttempts && SqlErrors.IsDeadlock(ex))
            {
                _db.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(20, 80) * attempt);
            }
        }
    }

    private async Task<OrderDto> CheckoutOnceAsync(int userId, CheckoutRequest request)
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

        string? paymentReference = null;
        DateTime? paymentSubmittedAt = null;
        if (PaymentMethods.IsManualTransfer(paymentMethod))
        {
            var setting = await _db.PaymentSettings.AsNoTracking().FirstOrDefaultAsync(x => x.PaymentMethod == paymentMethod);
            if (setting is null || !PaymentRules.IsAvailable(setting))
                throw new ApiException(StatusCodes.Status400BadRequest, $"{paymentMethod} is not currently available. Please choose another payment method.");
            paymentReference = PaymentRules.CleanReference(request.PaymentReference);
            paymentSubmittedAt = request.PaymentTransferredAt?.ToUniversalTime()
                ?? throw new ApiException(StatusCodes.Status400BadRequest, "Transaction date/time is required for manual transfer payments.");

            // Friendly early answer; the unique index is what guarantees it under concurrency.
            var referenceKey = PaymentRules.ReferenceKey(paymentMethod, paymentReference);
            if (await _db.Orders.AsNoTracking().AnyAsync(o => o.PaymentReferenceKey == referenceKey))
                throw new ApiException(StatusCodes.Status409Conflict, PaymentRules.DuplicateReferenceMessage);
        }

        // The receipt is uploaded after the order exists, so a transfer starts without one.
        var paymentStatus = paymentMethod == PaymentMethods.CashOnDelivery
            ? PaymentStatuses.AwaitingCollection
            : PaymentStatuses.AwaitingReceipt;

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var cartItems = await LoadCartAsync(userId);
            var subtotal = PriceCart(cartItems);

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
                    // The order stores the address id, so it must exist first; a failed checkout rolls it back.
                    await _db.SaveChangesAsync();
                }
            }

            var location = await ResolveDeliveryLocationAsync(request.DeliveryLocationId, city);
            var (coupon, discountAmount) = await ResolveCouponAsync(request.CouponCode, subtotal);
            var deliveryFee = location.DeliveryFee;

            var total = subtotal + deliveryFee - discountAmount;
            if (request.ExpectedTotal.HasValue && request.ExpectedTotal.Value != total)
                throw new ApiException(StatusCodes.Status409Conflict,
                    $"The order total is now Rs {total:N2}. Review the updated total before placing the order.");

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
            await RollbackQuietlyAsync(transaction);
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
            ClosePaymentOnCancel(order, userId, isAdmin ? "Admin" : order.CustomerName);
            order.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return await GetOrderDtoAsync(order.Id);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    public async Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus status, string? reason = null, int? actorUserId = null, string? actorName = null)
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
                ClosePaymentOnCancel(order, actorUserId, actorName ?? "Admin");
            }

            if (status is OrderStatus.Processing or OrderStatus.Shipped or OrderStatus.Delivered)
            {
                if (PaymentMethods.IsManualTransfer(order.PaymentMethod) && order.PaymentStatus != PaymentStatuses.Verified)
                    throw new ApiException(StatusCodes.Status409Conflict, "Manual transfer payment must be verified before this order can move forward.");
            }

            if (status == OrderStatus.Delivered && order.PaymentMethod == PaymentMethods.CashOnDelivery &&
                order.PaymentStatus == PaymentStatuses.AwaitingCollection)
            {
                var oldPaymentStatus = order.PaymentStatus;
                order.PaymentStatus = PaymentStatuses.Collected;
                order.PaymentCollectedAt = DateTime.UtcNow;
                _db.OrderPaymentAudits.Add(PaymentRules.Audit(order, actorUserId, actorName ?? "Admin", "CashCollected", oldPaymentStatus, null));
            }

            order.Status = status;
            order.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return await GetOrderDtoAsync(order.Id);
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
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

            if (order.PaymentStatus == PaymentStatuses.Verified)
                throw new ApiException(StatusCodes.Status409Conflict, "This order has a verified payment and must be kept as a financial record.");

            _db.Orders.Remove(order);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await RollbackQuietlyAsync(transaction);
            throw;
        }
    }

    private Task<List<CartItem>> LoadCartAsync(int userId) => _db.CartItems
        .Include(c => c.ProductVariant)
        .ThenInclude(v => v!.Product)
        .ThenInclude(p => p!.Category)
        .Include(c => c.ProductVariant)
        .ThenInclude(v => v!.Inventory)
        .Where(c => c.UserId == userId)
        .ToListAsync();

    private static decimal PriceCart(List<CartItem> cartItems)
    {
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

        return Math.Round(subtotal, 2);
    }

    /// <summary>
    /// Finds the one active delivery area for an order. The charge always comes from that area, so an order is
    /// refused rather than delivered for free when no area applies.
    /// </summary>
    private async Task<DeliveryLocation> ResolveDeliveryLocationAsync(int? deliveryLocationId, string city)
    {
        if (deliveryLocationId.HasValue)
        {
            var selected = await _db.DeliveryLocations
                .FirstOrDefaultAsync(d => d.Id == deliveryLocationId.Value && d.IsActive)
                ?? throw new ApiException(StatusCodes.Status400BadRequest, "The selected delivery location is not available.");
            if (!string.Equals(selected.City.Trim(), city.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ApiException(StatusCodes.Status400BadRequest, "The selected delivery area does not match the shipping address city.");
            return selected;
        }

        var locations = await _db.DeliveryLocations.Where(d => d.IsActive).OrderBy(d => d.Id).ToListAsync();
        var matches = locations.Where(d => string.Equals(d.City.Trim(), city.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new ApiException(StatusCodes.Status400BadRequest, "Delivery is not currently available in the address city."),
            _ => throw new ApiException(StatusCodes.Status400BadRequest, $"Choose your delivery area in {matches[0].City.Trim()} to see the delivery charge.")
        };
    }

    private async Task<(Coupon? Coupon, decimal Discount)> ResolveCouponAsync(string? code, decimal subtotal)
    {
        if (string.IsNullOrWhiteSpace(code)) return (null, 0);
        var result = await _couponService.ValidateAsync(code, subtotal);
        if (!result.IsValid) throw new ApiException(StatusCodes.Status400BadRequest, result.Message);
        return (result.Coupon, result.DiscountAmount);
    }

    /// <summary>
    /// Closes an unpaid payment and frees its reference so the customer can reorder with the same transfer.
    /// Confirmed money stays Verified and keeps its reference claimed.
    /// </summary>
    private void ClosePaymentOnCancel(Order order, int? actorUserId, string actorName)
    {
        if (order.PaymentStatus is PaymentStatuses.Verified or PaymentStatuses.Collected) return;
        var oldStatus = order.PaymentStatus;
        order.PaymentStatus = PaymentStatuses.Cancelled;
        order.PaymentReferenceKey = null;
        _db.OrderPaymentAudits.Add(PaymentRules.Audit(order, actorUserId, actorName, "OrderCancelled", oldStatus, order.CancellationReason));
    }

    private static async Task RollbackQuietlyAsync(IDbContextTransaction transaction)
    {
        // A deadlock victim's transaction is already gone; a rollback error must not hide the original one.
        try { await transaction.RollbackAsync(); }
        catch (InvalidOperationException) { }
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
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .Include(o => o.DeliveryLocation)
            .FirstOrDefaultAsync(o => o.Id == orderId);

        if (order == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Order not found.");
        }

        return DtoMapper.ToDto(order);
    }
}

