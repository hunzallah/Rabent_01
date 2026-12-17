using Rabbent.UI.Models;

namespace Rabbent.UI.Authentication;

public sealed class AuthSessionState : IAuthState
{
    private readonly object _sync = new();
    private UserSession? _current;

    public UserSession? Current
    {
        get
        {
            lock (_sync)
            {
                return _current;
            }
        }
    }

    public bool IsAuthenticated => Current is { IsExpired: false };

    public event Action? Changed;

    public void Set(UserSession? session)
    {
        lock (_sync)
        {
            _current = session;
        }

        Changed?.Invoke();
    }

    public void UpdateUser(UserDto user)
    {
        lock (_sync)
        {
            if (_current is null)
            {
                return;
            }

            _current = new UserSession
            {
                Token = _current.Token,
                ExpiresAt = _current.ExpiresAt,
                User = user
            };
        }

        Changed?.Invoke();
    }
}
