using Rabbent.UI.Models;

namespace Rabbent.UI.Authentication;

public interface IAuthState
{
    UserSession? Current { get; }

    bool IsAuthenticated { get; }

    event Action? Changed;

    void Set(UserSession? session);

    void UpdateUser(UserDto user);
}
