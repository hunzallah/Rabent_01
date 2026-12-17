using Rabbent.UI.Models;
using Rabbent.UI.Services;

namespace Rabbent.UI.Authentication;

public sealed class AuthenticationService : IAuthenticationService
{
    private readonly IApiClient _api;
    private readonly ITokenStore _tokenStore;
    private readonly IAuthState _authState;
    private readonly IAuthenticationTicketStore _ticketStore;

    public AuthenticationService(
        IApiClient api,
        ITokenStore tokenStore,
        IAuthState authState,
        IAuthenticationTicketStore ticketStore)
    {
        _api = api;
        _tokenStore = tokenStore;
        _authState = authState;
        _ticketStore = ticketStore;
    }

    public async Task<UserSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var response = await _api.PostAsync<LoginRequest, AuthResponse>(
            ApiRoutes.AuthLogin,
            request,
            cancellationToken);

        return await CompleteSignInAsync(response, cancellationToken);
    }

    public async Task<UserSession> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var response = await _api.PostAsync<RegisterRequest, AuthResponse>(
            ApiRoutes.AuthRegister,
            request,
            cancellationToken);

        return await CompleteSignInAsync(response, cancellationToken);
    }

    public async Task<UserSession?> RestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        var token = await _tokenStore.GetTokenAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            _authState.Set(null);
            return null;
        }

        var expiresAt = await _tokenStore.GetExpiresAtAsync(cancellationToken);
        if (expiresAt.HasValue && expiresAt.Value <= DateTimeOffset.UtcNow)
        {
            await ClearLocalStateAsync(cancellationToken);
            return null;
        }

        try
        {
            var user = await _api.GetAsync<UserDto>(ApiRoutes.AuthMe, cancellationToken);
            if (user is null)
            {
                await ClearLocalStateAsync(cancellationToken);
                return null;
            }

            var session = new UserSession
            {
                Token = token,
                ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddHours(1),
                User = user
            };

            _authState.Set(session);
            return session;
        }
        catch (ApiException exception) when (exception.StatusCode is 401 or 403)
        {
            await ClearLocalStateAsync(cancellationToken);
            return null;
        }
    }

    public async Task<UserDto?> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        var user = await _api.GetAsync<UserDto>(ApiRoutes.AuthMe, cancellationToken);
        if (user is not null)
        {
            _authState.UpdateUser(user);
        }

        return user;
    }

    public async Task<UserDto?> UpdateProfileAsync(
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _api.PutAsync<UpdateProfileRequest, UserDto>(
            ApiRoutes.AuthProfile,
            request,
            cancellationToken);

        if (user is not null)
        {
            _authState.UpdateUser(user);
        }

        return user;
    }

    public async Task ChangePasswordAsync(
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        await _api.PutAsync<ChangePasswordRequest, ApiMessage>(
            ApiRoutes.AuthChangePassword,
            request,
            cancellationToken);
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _ticketStore.SignOutAsync(cancellationToken);
        }
        finally
        {
            await ClearLocalStateAsync(cancellationToken);
        }
    }

    private async Task<UserSession> CompleteSignInAsync(
        AuthResponse? response,
        CancellationToken cancellationToken)
    {
        if (response is null || string.IsNullOrWhiteSpace(response.Token))
        {
            throw new ApiException(500, "The API returned an invalid authentication response.");
        }

        var session = UserSession.FromResponse(response);
        await _tokenStore.SaveAsync(session.Token, session.ExpiresAt, cancellationToken);

        try
        {
            await _ticketStore.SignInAsync(session, cancellationToken);
        }
        catch
        {
            await _tokenStore.ClearAsync(cancellationToken);
            throw;
        }

        _authState.Set(session);
        return session;
    }

    private async Task ClearLocalStateAsync(CancellationToken cancellationToken)
    {
        await _tokenStore.ClearAsync(cancellationToken);
        _authState.Set(null);
    }
}
