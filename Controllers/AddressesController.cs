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
[Route("api/addresses")]
[Authorize]
public class AddressesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICurrentUserService _currentUser;

    public AddressesController(AppDbContext db, ICurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var userId = _currentUser.GetRequiredUserId();
        var addresses = await _db.Addresses
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.IsDefault)
            .ThenByDescending(a => a.CreatedAt)
            .ToListAsync();

        return Ok(addresses.Select(DtoMapper.ToDto).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var userId = _currentUser.GetRequiredUserId();
        var address = await _db.Addresses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (address == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Address not found.");
        }

        return Ok(DtoMapper.ToDto(address));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] AddressRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var hasAny = await _db.Addresses.AnyAsync(a => a.UserId == userId);
        var makeDefault = request.IsDefault || !hasAny;

        if (makeDefault)
        {
            var existingDefaults = await _db.Addresses.Where(a => a.UserId == userId && a.IsDefault).ToListAsync();
            foreach (var existing in existingDefaults)
            {
                existing.IsDefault = false;
            }
        }

        var address = new Address
        {
            UserId = userId,
            Label = string.IsNullOrWhiteSpace(request.Label) ? "Home" : request.Label.Trim(),
            FullName = request.FullName.Trim(),
            Phone = request.Phone.Trim(),
            AddressLine1 = request.AddressLine1.Trim(),
            AddressLine2 = request.AddressLine2?.Trim(),
            City = request.City.Trim(),
            State = request.State?.Trim(),
            PostalCode = request.PostalCode?.Trim(),
            Country = request.Country.Trim(),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            IsDefault = makeDefault
        };

        _db.Addresses.Add(address);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return StatusCode(StatusCodes.Status201Created, DtoMapper.ToDto(address));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] AddressRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var address = await _db.Addresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (address == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Address not found.");
        }

        var wasDefault = address.IsDefault;
        var otherAddresses = await _db.Addresses.Where(a => a.UserId == userId && a.Id != id).OrderByDescending(a => a.CreatedAt).ToListAsync();
        var otherAddressExists = otherAddresses.Count > 0;
        var makeDefault = request.IsDefault || (address.IsDefault && !otherAddressExists);
        if (makeDefault && !address.IsDefault)
        {
            var existingDefaults = await _db.Addresses.Where(a => a.UserId == userId && a.IsDefault).ToListAsync();
            foreach (var existing in existingDefaults)
            {
                existing.IsDefault = false;
            }
        }

        address.Label = string.IsNullOrWhiteSpace(request.Label) ? "Home" : request.Label.Trim();
        address.FullName = request.FullName.Trim();
        address.Phone = request.Phone.Trim();
        address.AddressLine1 = request.AddressLine1.Trim();
        address.AddressLine2 = request.AddressLine2?.Trim();
        address.City = request.City.Trim();
        address.State = request.State?.Trim();
        address.PostalCode = request.PostalCode?.Trim();
        address.Country = request.Country.Trim();
        address.Latitude = request.Latitude;
        address.Longitude = request.Longitude;
        address.IsDefault = makeDefault;

        await _db.SaveChangesAsync();
        if (wasDefault && !request.IsDefault && otherAddressExists)
        {
            var replacement = otherAddresses.FirstOrDefault();
            if (replacement is not null) { replacement.IsDefault = true; await _db.SaveChangesAsync(); }
        }
        await transaction.CommitAsync();
        return Ok(DtoMapper.ToDto(address));
    }

    [HttpPut("{id:int}/set-default")]
    public async Task<IActionResult> SetDefault(int id)
    {
        var userId = _currentUser.GetRequiredUserId();
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var addresses = await _db.Addresses.Where(a => a.UserId == userId).ToListAsync();
        var address = addresses.FirstOrDefault(a => a.Id == id);

        if (address == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Address not found.");
        }

        foreach (var item in addresses)
        {
            item.IsDefault = item.Id == id;
        }

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(DtoMapper.ToDto(address));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var userId = _currentUser.GetRequiredUserId();
        var address = await _db.Addresses.FirstOrDefaultAsync(a => a.Id == id && a.UserId == userId);
        if (address == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Address not found.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var orders = await _db.Orders.Where(o => o.AddressId == id).ToListAsync();
            foreach (var order in orders)
            {
                order.AddressId = null;
            }

            var wasDefault = address.IsDefault;
            _db.Addresses.Remove(address);
            await _db.SaveChangesAsync();

            if (wasDefault)
            {
                var replacement = await _db.Addresses
                    .Where(a => a.UserId == userId)
                    .OrderByDescending(a => a.CreatedAt)
                    .FirstOrDefaultAsync();

                if (replacement != null)
                {
                    replacement.IsDefault = true;
                    await _db.SaveChangesAsync();
                }
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return NoContent();
    }

    [HttpGet("admin/all")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminGetAll([FromQuery] string? search, [FromQuery] int? userId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _db.Addresses.AsNoTracking().Include(a => a.User).AsQueryable();
        if (userId.HasValue) query = query.Where(a => a.UserId == userId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(a => a.FullName.Contains(term) || a.Phone.Contains(term) ||
                a.AddressLine1.Contains(term) || a.City.Contains(term) || a.User!.Email.Contains(term));
        }

        var total = await query.CountAsync();
        var items = await query.OrderBy(a => a.User!.Email).ThenByDescending(a => a.IsDefault)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return Ok(PagedResult<AdminAddressDto>.Create(items.Select(ToAdminDto).ToList(), total, page, pageSize));
    }

    [HttpGet("admin/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminGetById(int id)
    {
        var address = await _db.Addresses.AsNoTracking().Include(a => a.User).FirstOrDefaultAsync(a => a.Id == id);
        if (address is null) throw new ApiException(StatusCodes.Status404NotFound, "Address not found.");
        return Ok(ToAdminDto(address));
    }

    [HttpPost("admin")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminCreate([FromBody] AdminAddressRequest request)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId && u.IsActive);
        if (user is null) throw new ApiException(StatusCodes.Status404NotFound, "Active customer not found.");
        var hasAddresses = await _db.Addresses.AnyAsync(a => a.UserId == user.Id);
        var address = NewAddress(request, user.Id, request.IsDefault || !hasAddresses);
        if (address.IsDefault)
            foreach (var current in await _db.Addresses.Where(a => a.UserId == user.Id && a.IsDefault).ToListAsync()) current.IsDefault = false;
        _db.Addresses.Add(address);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();
        address.User = user;
        return StatusCode(StatusCodes.Status201Created, ToAdminDto(address));
    }

    [HttpPut("admin/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminUpdate(int id, [FromBody] AdminAddressRequest request)
    {
        var address = await _db.Addresses.Include(a => a.User).FirstOrDefaultAsync(a => a.Id == id);
        if (address is null) throw new ApiException(StatusCodes.Status404NotFound, "Address not found.");
        if (request.UserId != address.UserId)
            throw new ApiException(StatusCodes.Status400BadRequest, "An existing address cannot be reassigned to another customer.");
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var wasDefault = address.IsDefault;
        var otherAddresses = await _db.Addresses.Where(a => a.UserId == address.UserId && a.Id != id).OrderByDescending(a => a.CreatedAt).ToListAsync();
        var otherAddressExists = otherAddresses.Count > 0;
        var makeDefault = request.IsDefault || (wasDefault && !otherAddressExists);
        if (makeDefault && !wasDefault)
            foreach (var current in await _db.Addresses.Where(a => a.UserId == address.UserId && a.IsDefault).ToListAsync()) current.IsDefault = false;
        ApplyAddress(address, request);
        address.IsDefault = makeDefault;
        await _db.SaveChangesAsync();
        if (wasDefault && !request.IsDefault && otherAddressExists)
        {
            var replacement = otherAddresses.FirstOrDefault();
            if (replacement is not null) { replacement.IsDefault = true; await _db.SaveChangesAsync(); }
        }
        await transaction.CommitAsync();
        return Ok(ToAdminDto(address));
    }

    [HttpDelete("admin/{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AdminDelete(int id)
    {
        var address = await _db.Addresses.FirstOrDefaultAsync(a => a.Id == id);
        if (address is null) throw new ApiException(StatusCodes.Status404NotFound, "Address not found.");
        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var userId = address.UserId;
            var wasDefault = address.IsDefault;
            foreach (var order in await _db.Orders.Where(o => o.AddressId == id).ToListAsync()) order.AddressId = null;
            _db.Addresses.Remove(address);
            await _db.SaveChangesAsync();
            if (wasDefault)
            {
                var replacement = await _db.Addresses.Where(a => a.UserId == userId).OrderByDescending(a => a.CreatedAt).FirstOrDefaultAsync();
                if (replacement is not null) { replacement.IsDefault = true; await _db.SaveChangesAsync(); }
            }
            await transaction.CommitAsync();
        }
        catch { await transaction.RollbackAsync(); throw; }
        return NoContent();
    }

    private static Address NewAddress(AddressRequest request, int userId, bool isDefault) => new()
    {
        UserId = userId, Label = string.IsNullOrWhiteSpace(request.Label) ? "Home" : request.Label.Trim(),
        FullName = request.FullName.Trim(), Phone = request.Phone.Trim(), AddressLine1 = request.AddressLine1.Trim(),
        AddressLine2 = request.AddressLine2?.Trim(), City = request.City.Trim(), State = request.State?.Trim(),
        PostalCode = request.PostalCode?.Trim(), Country = request.Country.Trim(), Latitude = request.Latitude,
        Longitude = request.Longitude, IsDefault = isDefault
    };

    private static void ApplyAddress(Address address, AddressRequest request)
    {
        address.Label = string.IsNullOrWhiteSpace(request.Label) ? "Home" : request.Label.Trim();
        address.FullName = request.FullName.Trim(); address.Phone = request.Phone.Trim();
        address.AddressLine1 = request.AddressLine1.Trim(); address.AddressLine2 = request.AddressLine2?.Trim();
        address.City = request.City.Trim(); address.State = request.State?.Trim(); address.PostalCode = request.PostalCode?.Trim();
        address.Country = request.Country.Trim(); address.Latitude = request.Latitude; address.Longitude = request.Longitude;
    }

    private static AdminAddressDto ToAdminDto(Address address)
    {
        var dto = DtoMapper.ToDto(address);
        return new AdminAddressDto
        {
            Id = dto.Id, UserId = address.UserId, UserName = address.User?.FullName ?? string.Empty,
            UserEmail = address.User?.Email ?? string.Empty, Label = dto.Label, FullName = dto.FullName,
            Phone = dto.Phone, AddressLine1 = dto.AddressLine1, AddressLine2 = dto.AddressLine2,
            City = dto.City, State = dto.State, PostalCode = dto.PostalCode, Country = dto.Country,
            Latitude = dto.Latitude, Longitude = dto.Longitude, IsDefault = dto.IsDefault, CreatedAt = dto.CreatedAt
        };
    }
}
