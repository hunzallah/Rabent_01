using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Roles = Roles.Admin)]
public class UsersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasherService _passwordHasher;
    private readonly ICurrentUserService _currentUser;

    public UsersController(AppDbContext db, IPasswordHasherService passwordHasher, ICurrentUserService currentUser)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] string? role,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.FullName.Contains(term) || u.Email.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            query = query.Where(u => u.Role == role);
        }

        var total = await query.CountAsync();
        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(PagedResult<UserDto>.Create(users.Select(DtoMapper.ToDto).ToList(), total, page, pageSize));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "User not found.");
        }

        return Ok(DtoMapper.ToDto(user));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] AdminCreateUserRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == email))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "An account with this email already exists.");
        }

        if (request.Role != Roles.Admin && request.Role != Roles.Customer)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Role must be either Admin or Customer.");
        }

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = _passwordHasher.Hash(request.Password),
            Phone = request.Phone?.Trim(),
            Role = request.Role,
            IsActive = true
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        return StatusCode(StatusCodes.Status201Created, DtoMapper.ToDto(user));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] AdminUpdateUserRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "User not found.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        if (request.Role != Roles.Admin && request.Role != Roles.Customer)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "Role must be either Admin or Customer.");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == email && u.Id != id))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "An account with this email already exists.");
        }

        if (id == _currentUser.UserId && (request.Role != Roles.Admin || !request.IsActive))
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "You cannot remove your own admin access or deactivate your own account.");
        }

        if (user.Role == Roles.Admin && user.IsActive && (request.Role != Roles.Admin || !request.IsActive))
        {
            var activeAdmins = await _db.Users.CountAsync(u => u.Role == Roles.Admin && u.IsActive);
            if (activeAdmins <= 1)
                throw new ApiException(StatusCodes.Status409Conflict, "The last active administrator cannot be deactivated or demoted.");
        }

        user.FullName = request.FullName.Trim();
        user.Email = email;
        user.Phone = request.Phone?.Trim();
        user.Role = request.Role;
        user.IsActive = request.IsActive;

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(DtoMapper.ToDto(user));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (id == _currentUser.UserId)
        {
            throw new ApiException(StatusCodes.Status400BadRequest, "You cannot delete your own account.");
        }

        var user = await _db.Users
            .Include(u => u.Orders)
            .FirstOrDefaultAsync(u => u.Id == id);

        if (user == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "User not found.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        if (user.Role == Roles.Admin)
        {
            var adminCount = await _db.Users.CountAsync(u => u.Role == Roles.Admin && u.IsActive);
            if (adminCount <= 1)
            {
                throw new ApiException(StatusCodes.Status400BadRequest, "The last active administrator cannot be deleted.");
            }
        }

        foreach (var order in user.Orders)
        {
            order.UserId = null;
            order.AddressId = null;
        }

        // Payment history keeps the recorded actor name; only the link to the deleted account is cleared.
        foreach (var order in await _db.Orders.Where(o => o.PaymentVerifiedByUserId == id).ToListAsync())
            order.PaymentVerifiedByUserId = null;
        await _db.OrderPaymentAudits.Where(a => a.ActorUserId == id)
            .ExecuteUpdateAsync(update => update.SetProperty(a => a.ActorUserId, (int?)null));

        _db.Users.Remove(user);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return NoContent();
    }
}
