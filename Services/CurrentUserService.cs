using System.Security.Claims;
using Rabbent.Api.Models;

namespace Rabbent.Api.Services;

public interface ICurrentUserService
{
    int? UserId { get; }
    string? Email { get; }
    string? Role { get; }
    bool IsAdmin { get; }
    int GetRequiredUserId();
}

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public int? UserId
    {
        get
        {
            var value = _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(value, out var id) ? id : null;
        }
    }

    public string? Email => _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Email);
    public string? Role => _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Role);
    public bool IsAdmin => string.Equals(Role, Models.Roles.Admin, StringComparison.OrdinalIgnoreCase);

    public int GetRequiredUserId()
    {
        return UserId ?? throw new UnauthorizedAccessException("Authentication is required.");
    }
}
