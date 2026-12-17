using Rabbent.Api.DTOs;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Helpers;

public static class DtoMapper
{
    public static UserDto ToDto(User user)
    {
        return new UserDto
        {
            Id = user.Id,
            FullName = user.FullName,
            Email = user.Email,
            Phone = user.Phone,
            Role = user.Role,
            IsActive = user.IsActive,
            CreatedAt = user.CreatedAt
        };
    }

    public static CategoryDto ToDto(Category category)
    {
        return new CategoryDto
        {
            Id = category.Id,
            Name = category.Name,
            Description = category.Description,
            ImageUrl = category.ImageUrl,
            IsActive = category.IsActive,
            ProductCount = category.Products?.Count ?? 0,
            CreatedAt = category.CreatedAt
        };
    }

    public static decimal EffectivePrice(Product product)
    {
        return product.DiscountPrice ?? product.Price;
    }

    public static int TotalStock(Product product)
    {
        return product.Variants
            .Where(v => v.IsActive)
            .Sum(v => v.Inventory?.Quantity ?? 0);
    }

    public static double AverageRating(Product product)
    {
        var ratings = product.Reviews?.Where(r => r.IsApproved).Select(r => r.Rating).ToList() ?? new List<int>();
        return ratings.Count == 0 ? 0 : Math.Round(ratings.Average(), 2);
    }

    public static int ReviewCount(Product product)
    {
        return product.Reviews?.Count(r => r.IsApproved) ?? 0;
    }

    public static ProductDto ToDto(Product product)
    {
        var stock = TotalStock(product);
        return new ProductDto
        {
            Id = product.Id,
            Name = product.Name,
            Description = product.Description,
            CategoryId = product.CategoryId,
            CategoryName = product.Category?.Name ?? string.Empty,
            Brand = product.Brand,
            Price = product.Price,
            DiscountPrice = product.DiscountPrice,
            EffectivePrice = EffectivePrice(product),
            ImageUrl = product.ImageUrl,
            IsActive = product.IsActive,
            TotalStock = stock,
            InStock = stock > 0,
            AverageRating = AverageRating(product),
            ReviewCount = ReviewCount(product),
            CreatedAt = product.CreatedAt,
            Variants = product.Variants.Select(ToDto).ToList(),
            Images = ToImageDtos(product)
        };
    }

    /// <summary>The gallery with the main picture first.</summary>
    public static List<ProductImageDto> ToImageDtos(Product product)
    {
        var images = product.Images.OrderBy(i => i.SortOrder).ThenBy(i => i.Id).Select(i => new ProductImageDto
        {
            Id = i.Id,
            Url = i.Url,
            IsPrimary = i.Url == product.ImageUrl,
            IsUploaded = ProductImageService.StoredNameFrom(i.Url) is not null
        }).ToList();
        if (!string.IsNullOrWhiteSpace(product.ImageUrl) && images.All(i => !i.IsPrimary))
            images.Add(new ProductImageDto { Url = product.ImageUrl, IsPrimary = true, IsUploaded = ProductImageService.StoredNameFrom(product.ImageUrl) is not null });
        return images.OrderByDescending(i => i.IsPrimary).ToList();
    }

    public static ProductListItemDto ToListItemDto(Product product)
    {
        var stock = TotalStock(product);
        return new ProductListItemDto
        {
            Id = product.Id,
            Name = product.Name,
            CategoryId = product.CategoryId,
            CategoryName = product.Category?.Name ?? string.Empty,
            Brand = product.Brand,
            Price = product.Price,
            DiscountPrice = product.DiscountPrice,
            EffectivePrice = EffectivePrice(product),
            ImageUrl = product.ImageUrl,
            IsActive = product.IsActive,
            TotalStock = stock,
            InStock = stock > 0,
            AverageRating = AverageRating(product),
            ReviewCount = ReviewCount(product),
            CreatedAt = product.CreatedAt
        };
    }

    public static ProductVariantDto ToDto(ProductVariant variant)
    {
        var stock = variant.Inventory?.Quantity ?? 0;
        return new ProductVariantDto
        {
            Id = variant.Id,
            ProductId = variant.ProductId,
            ProductName = variant.Product?.Name,
            Size = variant.Size,
            Color = variant.Color,
            Sku = variant.Sku,
            IsActive = variant.IsActive,
            StockQuantity = stock,
            LowStockThreshold = variant.Inventory?.LowStockThreshold ?? 0,
            InStock = stock > 0
        };
    }

    public static InventoryDto ToDto(Inventory inventory)
    {
        var variant = inventory.ProductVariant;
        return new InventoryDto
        {
            Id = inventory.Id,
            ProductVariantId = inventory.ProductVariantId,
            ProductId = variant?.ProductId ?? 0,
            ProductName = variant?.Product?.Name ?? string.Empty,
            Sku = variant?.Sku ?? string.Empty,
            Size = variant?.Size ?? string.Empty,
            Color = variant?.Color ?? string.Empty,
            Quantity = inventory.Quantity,
            LowStockThreshold = inventory.LowStockThreshold,
            IsLowStock = inventory.Quantity <= inventory.LowStockThreshold,
            UpdatedAt = inventory.UpdatedAt
        };
    }

    public static AddressDto ToDto(Address address)
    {
        return new AddressDto
        {
            Id = address.Id,
            Label = address.Label,
            FullName = address.FullName,
            Phone = address.Phone,
            AddressLine1 = address.AddressLine1,
            AddressLine2 = address.AddressLine2,
            City = address.City,
            State = address.State,
            PostalCode = address.PostalCode,
            Country = address.Country,
            Latitude = address.Latitude,
            Longitude = address.Longitude,
            IsDefault = address.IsDefault,
            CreatedAt = address.CreatedAt
        };
    }

    public static DeliveryLocationDto ToDto(DeliveryLocation location)
    {
        return new DeliveryLocationDto
        {
            Id = location.Id,
            Name = location.Name,
            City = location.City,
            DeliveryFee = location.DeliveryFee,
            EstimatedDeliveryDays = location.EstimatedDeliveryDays,
            IsActive = location.IsActive,
            CreatedAt = location.CreatedAt
        };
    }

    public static CartItemDto ToDto(CartItem item)
    {
        var variant = item.ProductVariant!;
        var product = variant.Product!;
        var unitPrice = EffectivePrice(product);
        var stock = variant.Inventory?.Quantity ?? 0;
        return new CartItemDto
        {
            Id = item.Id,
            ProductId = product.Id,
            ProductName = product.Name,
            ProductVariantId = variant.Id,
            Sku = variant.Sku,
            Size = variant.Size,
            Color = variant.Color,
            ImageUrl = product.ImageUrl,
            UnitPrice = unitPrice,
            Quantity = item.Quantity,
            StockAvailable = stock,
            LineTotal = unitPrice * item.Quantity
        };
    }

    public static WishlistItemDto ToDto(WishlistItem item)
    {
        var product = item.Product!;
        return new WishlistItemDto
        {
            Id = item.Id,
            ProductId = product.Id,
            ProductName = product.Name,
            ImageUrl = product.ImageUrl,
            Price = product.Price,
            DiscountPrice = product.DiscountPrice,
            EffectivePrice = EffectivePrice(product),
            InStock = TotalStock(product) > 0,
            CreatedAt = item.CreatedAt
        };
    }

    public static OrderItemDto ToDto(OrderItem item)
    {
        return new OrderItemDto
        {
            Id = item.Id,
            ProductId = item.ProductId,
            ProductVariantId = item.ProductVariantId,
            ProductName = item.ProductName,
            Size = item.Size,
            Color = item.Color,
            Sku = item.Sku,
            ImageUrl = item.Product?.ImageUrl,
            UnitPrice = item.UnitPrice,
            Quantity = item.Quantity,
            LineTotal = item.LineTotal
        };
    }

    public static OrderDto ToDto(Order order)
    {
        return new OrderDto
        {
            Id = order.Id,
            OrderNumber = order.OrderNumber,
            UserId = order.UserId,
            CustomerName = order.CustomerName,
            CustomerEmail = order.CustomerEmail,
            Status = order.Status.ToString(),
            PaymentMethod = order.PaymentMethod,
            PaymentStatus = order.PaymentStatus,
            PaymentReference = order.PaymentReference,
            PaymentSubmittedAt = order.PaymentSubmittedAt,
            PaymentVerifiedAt = order.PaymentVerifiedAt,
            PaymentRejectedAt = order.PaymentRejectedAt,
            PaymentCollectedAt = order.PaymentCollectedAt,
            PaymentVerifiedByName = order.PaymentVerifiedByName,
            PaymentRejectionReason = order.PaymentRejectionReason,
            HasPaymentReceipt = !string.IsNullOrWhiteSpace(order.PaymentReceiptPath),
            PaymentReceiptOriginalName = order.PaymentReceiptOriginalName,
            Subtotal = order.Subtotal,
            DeliveryFee = order.DeliveryFee,
            DiscountAmount = order.DiscountAmount,
            TotalAmount = order.TotalAmount,
            CouponCode = order.CouponCode,
            DeliveryLocationId = order.DeliveryLocationId,
            DeliveryLocationName = order.DeliveryLocationName ?? order.DeliveryLocation?.Name,
            ShippingFullName = order.ShippingFullName,
            ShippingPhone = order.ShippingPhone,
            ShippingAddressLine1 = order.ShippingAddressLine1,
            ShippingAddressLine2 = order.ShippingAddressLine2,
            ShippingCity = order.ShippingCity,
            ShippingState = order.ShippingState,
            ShippingPostalCode = order.ShippingPostalCode,
            ShippingCountry = order.ShippingCountry,
            Latitude = order.Latitude,
            Longitude = order.Longitude,
            Notes = order.Notes,
            CancellationReason = order.CancellationReason,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            Items = order.Items.Select(ToDto).ToList()
        };
    }

    public static OrderSummaryDto ToSummaryDto(Order order)
    {
        return new OrderSummaryDto
        {
            Id = order.Id,
            OrderNumber = order.OrderNumber,
            CustomerName = order.CustomerName,
            Status = order.Status.ToString(),
            PaymentMethod = order.PaymentMethod,
            PaymentStatus = order.PaymentStatus,
            PaymentRejectionReason = order.PaymentRejectionReason,
            HasPaymentReceipt = !string.IsNullOrWhiteSpace(order.PaymentReceiptPath),
            TotalAmount = order.TotalAmount,
            ItemCount = order.Items?.Sum(i => i.Quantity) ?? 0,
            CreatedAt = order.CreatedAt
        };
    }

    public static ReviewDto ToDto(Review review)
    {
        return new ReviewDto
        {
            Id = review.Id,
            ProductId = review.ProductId,
            ProductName = review.Product?.Name ?? string.Empty,
            UserId = review.UserId,
            UserName = review.User?.FullName ?? string.Empty,
            Rating = review.Rating,
            Comment = review.Comment,
            IsApproved = review.IsApproved,
            CreatedAt = review.CreatedAt
        };
    }

    public static CouponDto ToDto(Coupon coupon)
    {
        return new CouponDto
        {
            Id = coupon.Id,
            Code = coupon.Code,
            Description = coupon.Description,
            DiscountType = coupon.DiscountType.ToString(),
            DiscountValue = coupon.DiscountValue,
            MinOrderAmount = coupon.MinOrderAmount,
            MaxDiscountAmount = coupon.MaxDiscountAmount,
            StartsAt = coupon.StartsAt,
            ExpiresAt = coupon.ExpiresAt,
            UsageLimit = coupon.UsageLimit,
            TimesUsed = coupon.TimesUsed,
            IsActive = coupon.IsActive,
            IsExpired = coupon.ExpiresAt < DateTime.UtcNow,
            CreatedAt = coupon.CreatedAt
        };
    }

    public static BannerDto ToDto(Banner banner)
    {
        return new BannerDto
        {
            Id = banner.Id,
            Title = banner.Title,
            ImageUrl = banner.ImageUrl,
            LinkUrl = banner.LinkUrl,
            DisplayOrder = banner.DisplayOrder,
            IsActive = banner.IsActive,
            CreatedAt = banner.CreatedAt
        };
    }
}
