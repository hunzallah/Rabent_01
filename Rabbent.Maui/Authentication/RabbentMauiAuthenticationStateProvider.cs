namespace Rabbent.Maui.Authentication;

using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Rabbent.UI.Authentication;

public sealed class RabbentMauiAuthenticationStateProvider : AuthenticationStateProvider
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
    private readonly IAuthState _authState;
    private bool _subscribed;

    public RabbentMauiAuthenticationStateProvider(IAuthState authState)
    {
        _authState = authState;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        EnsureSubscribed();
        return Task.FromResult(new AuthenticationState(BuildPrincipal(_authState.Current)));
    }

    private void EnsureSubscribed()
    {
        if (_subscribed) return;
        _subscribed = true;
        _authState.Changed += () => NotifyAuthenticationStateChanged(Task.FromResult(new AuthenticationState(BuildPrincipal(_authState.Current))));
    }

    private static ClaimsPrincipal BuildPrincipal(UI.Models.UserSession? session)
    {
        if (session is not { IsExpired: false } s || string.IsNullOrWhiteSpace(s.Token))
            return Anonymous;

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, s.User.Id.ToString()),
            new(ClaimTypes.Name, s.User.FullName ?? string.Empty),
            new(ClaimTypes.Email, s.User.Email ?? string.Empty),
            new(ClaimTypes.Role, s.User.Role ?? "Customer")
        };
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "RabbentMauiSession"));
    }
}
