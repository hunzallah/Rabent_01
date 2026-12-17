namespace Rabbent.UI.Authentication;

public interface ITokenStore
{
    Task<string?> GetTokenAsync(CancellationToken cancellationToken = default);

    Task<DateTimeOffset?> GetExpiresAtAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
