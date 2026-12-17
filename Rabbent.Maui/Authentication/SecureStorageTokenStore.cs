using System.Globalization;
using Rabbent.UI.Authentication;

namespace Rabbent.Maui.Authentication;

public sealed class SecureStorageTokenStore : ITokenStore
{
    private const string TokenKey = "rabbent.api_token";
    private const string ExpiresKey = "rabbent.api_token_expires";

    public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        return SecureStorage.Default.GetAsync(TokenKey);
    }

    public async Task<DateTimeOffset?> GetExpiresAtAsync(CancellationToken cancellationToken = default)
    {
        var value = await SecureStorage.Default.GetAsync(ExpiresKey);

        return DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var expiresAt)
            ? expiresAt
            : null;
    }

    public async Task SaveAsync(
        string token,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken = default)
    {
        await SecureStorage.Default.SetAsync(TokenKey, token);
        await SecureStorage.Default.SetAsync(
            ExpiresKey,
            expiresAt.ToString("O", CultureInfo.InvariantCulture));
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        SecureStorage.Default.Remove(TokenKey);
        SecureStorage.Default.Remove(ExpiresKey);
        return Task.CompletedTask;
    }
}
