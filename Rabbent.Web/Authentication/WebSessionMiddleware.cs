using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Rabbent.UI.Authentication;
using Rabbent.UI.Models;

namespace Rabbent.Web.Authentication;

public static class WebSessionMiddlewareExtensions
{
    private const string AdminRole = "Admin";

    public static IApplicationBuilder UseRabbentWebSession(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            var authState = context.RequestServices.GetRequiredService<IAuthState>();
            var isAuthenticated = context.User.Identity?.IsAuthenticated == true;
            var isAdminRoute = context.Request.Path.StartsWithSegments("/admin");
            var isAccountRoute = context.Request.Path.StartsWithSegments("/account");
            var requiresAuthentication = isAdminRoute || isAccountRoute;

            if (!isAuthenticated)
            {
                authState.Set(null);

                if (requiresAuthentication)
                {
                    RedirectToLogin(context);
                    return;
                }

                await next();
                return;
            }

            var sessionId = context.User.FindFirstValue(WebTokenStore.SessionIdClaimType);
            var tokenStore = context.RequestServices.GetRequiredService<WebTokenStore>();

            if (!tokenStore.TryGetToken(sessionId, out var token, out var expiresAt))
            {
                await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                authState.Set(null);

                if (requiresAuthentication)
                {
                    RedirectToLogin(context, "Your session has expired. Please sign in again.");
                    return;
                }

                await next();
                return;
            }

            if (isAdminRoute && !context.User.IsInRole(AdminRole))
            {
                var returnUrl = context.Request.PathBase + context.Request.Path + context.Request.QueryString;
                context.Response.Redirect($"/access-denied?returnUrl={Uri.EscapeDataString(returnUrl)}");
                return;
            }

            authState.Set(CreateSession(context.User, token, expiresAt));
            await next();
        });
    }

    private static UserSession CreateSession(ClaimsPrincipal principal, string token, DateTimeOffset expiresAt)
    {
        _ = int.TryParse(
            principal.FindFirstValue(ClaimTypes.NameIdentifier),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var userId);

        return new UserSession
        {
            Token = token,
            ExpiresAt = expiresAt,
            User = new UserDto
            {
                Id = userId,
                FullName = principal.FindFirstValue(ClaimTypes.Name) ?? string.Empty,
                Email = principal.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                Phone = principal.FindFirstValue(WebAuthenticationTicketStore.PhoneClaimType),
                Role = principal.FindFirstValue(ClaimTypes.Role) ?? string.Empty,
                IsActive = true
            }
        };
    }

    private static void RedirectToLogin(HttpContext context, string? error = null)
    {
        var returnUrl = context.Request.PathBase + context.Request.Path + context.Request.QueryString;
        var target = $"/login?returnUrl={Uri.EscapeDataString(returnUrl)}";

        if (!string.IsNullOrWhiteSpace(error))
        {
            target += $"&error={Uri.EscapeDataString(error)}";
        }

        context.Response.Redirect(target);
    }
}
