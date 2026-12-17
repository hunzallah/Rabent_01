using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Rabbent.Api.Controllers;
using Rabbent.Api.DTOs;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Tests;

public sealed class SecurityAndDomainTests
{
    [Fact]
    public void PasswordHasher_UsesUniqueSaltsAndVerifiesOnlyMatchingPassword()
    {
        var hasher = new PasswordHasherService();
        var first = hasher.Hash("correct horse battery staple");
        var second = hasher.Hash("correct horse battery staple");

        Assert.NotEqual(first, second);
        Assert.Equal("600000", first.Split('.')[0]);
        Assert.False(hasher.NeedsRehash(first));
        Assert.True(hasher.Verify("correct horse battery staple", first));
        Assert.False(hasher.Verify("incorrect", first));
        Assert.False(hasher.Verify("correct horse battery staple", "invalid"));
        Assert.False(hasher.Verify("password", "2147483647.AAAAAAAAAAAAAAAAAAAAAA==.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA="));
    }

    [Fact]
    public void JwtToken_ContainsSubjectRoleIssuerAndExpiration()
    {
        var service = new JwtTokenService(Options.Create(new JwtOptions
        {
            Key = new string('k', 48), Issuer = "test-issuer", Audience = "test-client", ExpiryMinutes = 15
        }));
        var (token, expiresAt) = service.CreateToken(new User { Id = 42, FullName = "Test Customer", Email = "test@example.com", Role = Roles.Customer });
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal("test-issuer", parsed.Issuer);
        Assert.Contains("test-client", parsed.Audiences);
        Assert.Contains(parsed.Claims, claim => claim.Type == System.Security.Claims.ClaimTypes.NameIdentifier && claim.Value == "42");
        Assert.Contains(parsed.Claims, claim => claim.Type == System.Security.Claims.ClaimTypes.Role && claim.Value == Roles.Customer);
        Assert.True(expiresAt > DateTime.UtcNow);
    }

    [Fact]
    public void CouponValidation_CalculatesPercentageCapAndFixedDiscount()
    {
        foreach (var (type, value, maximum, expected) in new[]
        {
            (DiscountType.Percentage, 20m, (decimal?)10m, 10m),
            (DiscountType.Fixed, 75m, (decimal?)0m, 75m)
        })
        {
            var now = DateTime.UtcNow;
            var coupon = new Coupon
            {
                Code = "TEST", IsActive = true, DiscountType = type, DiscountValue = value,
                MaxDiscountAmount = maximum, StartsAt = now.AddDays(-1), ExpiresAt = now.AddDays(1),
                MinOrderAmount = 0
            };

            var result = CouponService.Validate(coupon, 100);
            Assert.True(result.IsValid);
            Assert.Equal(expected, result.DiscountAmount);
        }
    }

    [Fact]
    public void CouponValidation_RejectsInactiveExpiredAndExhaustedCoupons()
    {
        var now = DateTime.UtcNow;
        var coupon = new Coupon { Code = "TEST", IsActive = false, DiscountType = DiscountType.Fixed,
            DiscountValue = 10, StartsAt = now.AddDays(-2), ExpiresAt = now.AddDays(-1) };

        Assert.False(CouponService.Validate(coupon, 100).IsValid);
        coupon.IsActive = true;
        Assert.Contains("expired", CouponService.Validate(coupon, 100).Message, StringComparison.OrdinalIgnoreCase);
        coupon.ExpiresAt = now.AddDays(1); coupon.UsageLimit = 1; coupon.TimesUsed = 1;
        Assert.Contains("usage limit", CouponService.Validate(coupon, 100).Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CheckoutValidation_RequiresCompleteManualAddressAndCoordinatePair()
    {
        var request = new CheckoutRequest();
        Assert.NotEmpty(Validate(request));

        request.FullName = "Customer"; request.Phone = "123"; request.AddressLine1 = "One Main Street"; request.City = "Lahore";
        Assert.Empty(Validate(request));

        request.Latitude = 31.5;
        Assert.NotEmpty(Validate(request));
        request.Longitude = 74.3;
        Assert.Empty(Validate(request));
    }

    [Fact]
    public void PaymentMethodValidation_RequiresReferenceAndTransferTimeForManualTransfers()
    {
        Assert.Equal(PaymentMethods.CashOnDelivery, PaymentMethods.Normalize(null));
        Assert.Equal(PaymentMethods.CashOnDelivery, PaymentMethods.Normalize("CashOnDelivery"));
        Assert.Equal(PaymentMethods.JazzCash, PaymentMethods.Normalize("jazzcash"));
        Assert.Equal(PaymentMethods.Easypaisa, PaymentMethods.Normalize(" EASYPAISA "));
        Assert.Null(PaymentMethods.Normalize("card"));
        Assert.True(PaymentMethods.IsManualTransfer("JazzCash"));
        Assert.True(PaymentMethods.IsManualTransfer("easypaisa"));
        Assert.False(PaymentMethods.IsManualTransfer("COD"));

        var request = new CheckoutRequest
        {
            FullName = "Customer", Phone = "123", AddressLine1 = "One Main Street", City = "Lahore",
            PaymentMethod = "JazzCash"
        };
        var errors = Validate(request);
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(CheckoutRequest.PaymentReference)));
        Assert.Contains(errors, error => error.MemberNames.Contains(nameof(CheckoutRequest.PaymentTransferredAt)));

        request.PaymentReference = "TXN-123";
        request.PaymentTransferredAt = DateTime.UtcNow;
        Assert.DoesNotContain(Validate(request), error => error.MemberNames.Contains(nameof(CheckoutRequest.PaymentReference)));
        Assert.DoesNotContain(Validate(request), error => error.MemberNames.Contains(nameof(CheckoutRequest.PaymentTransferredAt)));
        Assert.Null(typeof(CheckoutRequest).GetProperty("TotalAmount"));
        Assert.Null(typeof(CheckoutRequest).GetProperty("Price"));
    }

    [Fact]
    public void SensitiveControllers_RequireAuthenticationAndAdminScopes()
    {
        Assert.Equal(Roles.Admin, typeof(UsersController).GetCustomAttribute<AuthorizeAttribute>()?.Roles);
        Assert.Equal(Roles.Admin, typeof(InventoryController).GetCustomAttribute<AuthorizeAttribute>()?.Roles);
        Assert.NotNull(typeof(CartController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.NotNull(typeof(AddressesController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal(Roles.Admin, Method<AddressesController>(nameof(AddressesController.AdminGetAll)).GetCustomAttribute<AuthorizeAttribute>()?.Roles);
        Assert.Equal(Roles.Admin, Method<OrdersController>(nameof(OrdersController.AdminDelete)).GetCustomAttribute<AuthorizeAttribute>()?.Roles);
        Assert.Equal(Roles.Customer, Method<ReviewsController>(nameof(ReviewsController.Create)).GetCustomAttribute<AuthorizeAttribute>()?.Roles);
        Assert.NotNull(Method<ReviewsController>(nameof(ReviewsController.Update)).GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void EveryRestAction_DeclaresAuthenticationOrAnonymousAccessAndAdminRoutesRequireAdmin()
    {
        var apiControllers = typeof(ProductsController).Assembly.GetTypes()
            .Where(type => type.IsClass && type.Name.EndsWith("Controller", StringComparison.Ordinal) && type.GetCustomAttribute<ApiControllerAttribute>() is not null);

        foreach (var controller in apiControllers)
        {
            var controllerAuthorization = controller.GetCustomAttribute<AuthorizeAttribute>();
            foreach (var action in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                var routes = action.GetCustomAttributes<HttpMethodAttribute>().ToList();
                if (routes.Count == 0) continue;

                var anonymous = action.GetCustomAttribute<AllowAnonymousAttribute>();
                var actionAuthorization = action.GetCustomAttribute<AuthorizeAttribute>();
                var effectiveAuthorization = actionAuthorization ?? controllerAuthorization;
                Assert.True(anonymous is not null || effectiveAuthorization is not null, $"{controller.Name}.{action.Name} must declare an authorization policy.");

                var route = string.Join('/', routes.Select(attribute => attribute.Template ?? string.Empty));
                if (route.Contains("admin", StringComparison.OrdinalIgnoreCase))
                    Assert.Equal(Roles.Admin, effectiveAuthorization?.Roles);
            }
        }
    }

    [Fact]
    public void OrderStatusTransitionPolicy_PreventsRestockingShippedOrDeliveredOrders()
    {
        var transition = typeof(OrderService).GetMethod("CanTransition", BindingFlags.NonPublic | BindingFlags.Static)!;
        Assert.True((bool)transition.Invoke(null, [OrderStatus.Pending, OrderStatus.Confirmed])!);
        Assert.True((bool)transition.Invoke(null, [OrderStatus.Processing, OrderStatus.Cancelled])!);
        Assert.False((bool)transition.Invoke(null, [OrderStatus.Shipped, OrderStatus.Cancelled])!);
        Assert.False((bool)transition.Invoke(null, [OrderStatus.Delivered, OrderStatus.Cancelled])!);
        Assert.False((bool)transition.Invoke(null, [OrderStatus.Cancelled, OrderStatus.Pending])!);
    }

    [Fact]
    public async Task ErrorMiddleware_UsesApiStatusAndDoesNotExposeUnexpectedExceptionDetails()
    {
        var apiContext = new DefaultHttpContext();
        apiContext.Response.Body = new MemoryStream();
        var apiMiddleware = new Rabbent.Api.Middleware.ErrorHandlingMiddleware(
            _ => throw new Rabbent.Api.Middleware.ApiException(StatusCodes.Status409Conflict, "Business conflict."),
            NullLogger<Rabbent.Api.Middleware.ErrorHandlingMiddleware>.Instance);
        await apiMiddleware.InvokeAsync(apiContext);
        Assert.Equal(StatusCodes.Status409Conflict, apiContext.Response.StatusCode);

        var unexpectedContext = new DefaultHttpContext();
        unexpectedContext.Response.Body = new MemoryStream();
        var unexpectedMiddleware = new Rabbent.Api.Middleware.ErrorHandlingMiddleware(
            _ => throw new InvalidOperationException("private database detail"),
            NullLogger<Rabbent.Api.Middleware.ErrorHandlingMiddleware>.Instance);
        await unexpectedMiddleware.InvokeAsync(unexpectedContext);
        Assert.Equal(StatusCodes.Status500InternalServerError, unexpectedContext.Response.StatusCode);
        unexpectedContext.Response.Body.Position = 0;
        using var reader = new StreamReader(unexpectedContext.Response.Body);
        var body = await reader.ReadToEndAsync();
        Assert.DoesNotContain("private database detail", body, StringComparison.Ordinal);
    }

    private static MethodInfo Method<T>(string name) => typeof(T).GetMethod(name)!;

    private static List<ValidationResult> Validate(object instance)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }
}
