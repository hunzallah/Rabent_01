using Rabbent.UI.Models;

namespace Rabbent.UI.Authentication;

public interface IAuthenticationTicketStore
{
    Task SignInAsync(UserSession session, CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);
}

public sealed class NoopAuthenticationTicketStore : IAuthenticationTicketStore
{
    public Task SignInAsync(UserSession session, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}
