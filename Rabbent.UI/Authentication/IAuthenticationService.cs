using Rabbent.UI.Models;

namespace Rabbent.UI.Authentication;

public interface IAuthenticationService
{
    Task<UserSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task<UserSession> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    Task<UserSession?> RestoreSessionAsync(CancellationToken cancellationToken = default);

    Task<UserDto?> GetCurrentUserAsync(CancellationToken cancellationToken = default);

    Task<UserDto?> UpdateProfileAsync(UpdateProfileRequest request, CancellationToken cancellationToken = default);

    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);
}
