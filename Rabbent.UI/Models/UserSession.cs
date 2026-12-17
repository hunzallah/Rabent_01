namespace Rabbent.UI.Models;

public sealed class UserSession
{
    public string Token { get; init; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; init; }

    public UserDto User { get; init; } = new();

    public bool IsExpired => ExpiresAt <= DateTimeOffset.UtcNow;

    public bool IsAdmin => string.Equals(User.Role, "Admin", StringComparison.OrdinalIgnoreCase);

    public static UserSession FromResponse(AuthResponse response)
    {
        var expiresAt = response.ExpiresAt.Kind == DateTimeKind.Utc
            ? response.ExpiresAt
            : DateTime.SpecifyKind(response.ExpiresAt, DateTimeKind.Utc);

        return new UserSession
        {
            Token = response.Token,
            ExpiresAt = new DateTimeOffset(expiresAt),
            User = response.User
        };
    }
}
