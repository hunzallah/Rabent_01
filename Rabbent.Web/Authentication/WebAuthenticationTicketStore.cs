using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Rabbent.UI.Authentication;
using Rabbent.UI.Models;

namespace Rabbent.Web.Authentication;

public sealed class WebAuthenticationTicketStore : IAuthenticationTicketStore
{
    public const string PhoneClaimType = "phone";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly WebTokenStore _tokenStore;

    public WebAuthenticationTicketStore(
        IHttpContextAccessor httpContextAccessor,
        WebTokenStore tokenStore)
    {
        _httpContextAccessor = httpContextAccessor;
        _tokenStore = tokenStore;
    }

    public async Task SignInAsync(UserSession session, CancellationToken cancellationToken = default)
    {
        var httpContext = _httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException(
                "Web sign-in must be initiated from an HTTP request, such as a static SSR login page or endpoint.");

        var sessionId = _tokenStore.SessionId
            ?? throw new InvalidOperationException("The API token was not stored before the authentication cookie was created.");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, session.User.Id.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, session.User.FullName),
            new(ClaimTypes.Email, session.User.Email),
            new(ClaimTypes.Role, session.User.Role),
            new(WebTokenStore.SessionIdClaimType, sessionId)
        };

        if (!string.IsNullOrWhiteSpace(session.User.Phone))
        {
            claims.Add(new Claim(PhoneClaimType, session.User.Phone));
        }

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme,
            ClaimTypes.Name,
            ClaimTypes.Role);

        await httpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = session.ExpiresAt,
                AllowRefresh = true
            });
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        var httpContext = _httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException(
                "Web sign-out must be initiated from an HTTP request, such as a static SSR page or endpoint.");

        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
