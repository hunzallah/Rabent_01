using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Caching.Memory;
using Rabbent.UI.Authentication;

namespace Rabbent.Web.Authentication;

public sealed class WebTokenStore : ITokenStore
{
    public const string SessionIdClaimType = "rabbent_session_id";
    private const string CacheKeyPrefix = "rabbent:api-token:";

    private readonly AuthenticationStateProvider _authenticationStateProvider;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IMemoryCache _cache;
    private string? _sessionId;

    public WebTokenStore(
        AuthenticationStateProvider authenticationStateProvider,
        IHttpContextAccessor httpContextAccessor,
        IMemoryCache cache)
    {
        _authenticationStateProvider = authenticationStateProvider;
        _httpContextAccessor = httpContextAccessor;
        _cache = cache;
    }

    public string? SessionId => _sessionId;

    public bool TryGetToken(string? sessionId, out string token, out DateTimeOffset expiresAt)
    {
        token = string.Empty;
        expiresAt = default;

        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return false;
        }

        var cacheKey = CacheKeyPrefix + sessionId;
        if (!_cache.TryGetValue(cacheKey, out TokenEntry? entry) || entry is null)
        {
            return false;
        }

        if (entry.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            _cache.Remove(cacheKey);
            return false;
        }

        token = entry.Token;
        expiresAt = entry.ExpiresAt;
        return true;
    }

    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        var entry = await GetEntryAsync(cancellationToken);
        return entry is not null && entry.ExpiresAt > DateTimeOffset.UtcNow ? entry.Token : null;
    }

    public async Task<DateTimeOffset?> GetExpiresAtAsync(CancellationToken cancellationToken = default)
    {
        var entry = await GetEntryAsync(cancellationToken);
        return entry?.ExpiresAt;
    }

    public Task SaveAsync(string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        _sessionId = Guid.NewGuid().ToString("N");
        Store(_sessionId, new TokenEntry(token, expiresAt));
        return Task.CompletedTask;
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        var sessionId = await GetSessionIdAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            _cache.Remove(CacheKeyPrefix + sessionId);
        }

        _sessionId = null;
    }

    private async Task<TokenEntry?> GetEntryAsync(CancellationToken cancellationToken)
    {
        var sessionId = await GetSessionIdAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return null;
        }

        return _cache.TryGetValue(CacheKeyPrefix + sessionId, out TokenEntry? entry) ? entry : null;
    }

    private async Task<string?> GetSessionIdAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_sessionId))
        {
            return _sessionId;
        }

        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is not null)
        {
            return httpContext.User.FindFirst(SessionIdClaimType)?.Value;
        }

        var authenticationState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        return authenticationState.User.FindFirst(SessionIdClaimType)?.Value;
    }

    private void Store(string sessionId, TokenEntry entry)
    {
        _cache.Set(
            CacheKeyPrefix + sessionId,
            entry,
            new MemoryCacheEntryOptions
            {
                AbsoluteExpiration = entry.ExpiresAt
            });
    }

    private sealed record TokenEntry(string Token, DateTimeOffset ExpiresAt);
}
