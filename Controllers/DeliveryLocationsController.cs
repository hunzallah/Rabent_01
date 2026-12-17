using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Data;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Middleware;
using Rabbent.Api.Models;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/delivery-locations")]
public class DeliveryLocationsController : ControllerBase
{
    private readonly AppDbContext _db;

    public DeliveryLocationsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetAll([FromQuery] bool includeInactive = false)
    {
        var canSeeInactive = includeInactive && User.IsInRole(Roles.Admin);

        var query = _db.DeliveryLocations.AsNoTracking().AsQueryable();
        if (!canSeeInactive)
        {
            query = query.Where(d => d.IsActive);
        }

        var locations = await query.OrderBy(d => d.City).ThenBy(d => d.Name).ToListAsync();
        return Ok(locations.Select(DtoMapper.ToDto).ToList());
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetById(int id)
    {
        var location = await _db.DeliveryLocations.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
        if (location == null || (!location.IsActive && !User.IsInRole(Roles.Admin)))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Delivery location not found.");
        }

        return Ok(DtoMapper.ToDto(location));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create([FromBody] DeliveryLocationRequest request)
    {
        await EnsureNameIsFreeAsync(request);
        var location = new DeliveryLocation
        {
            Name = request.Name.Trim(),
            City = request.City.Trim(),
            DeliveryFee = request.DeliveryFee,
            EstimatedDeliveryDays = request.EstimatedDeliveryDays,
            IsActive = request.IsActive
        };

        _db.DeliveryLocations.Add(location);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = location.Id }, DtoMapper.ToDto(location));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Update(int id, [FromBody] DeliveryLocationRequest request)
    {
        var location = await _db.DeliveryLocations.FirstOrDefaultAsync(d => d.Id == id);
        if (location == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Delivery location not found.");
        }

        await EnsureNameIsFreeAsync(request, id);
        location.Name = request.Name.Trim();
        location.City = request.City.Trim();
        location.DeliveryFee = request.DeliveryFee;
        location.EstimatedDeliveryDays = request.EstimatedDeliveryDays;
        location.IsActive = request.IsActive;

        await _db.SaveChangesAsync();
        return Ok(DtoMapper.ToDto(location));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var location = await _db.DeliveryLocations.FirstOrDefaultAsync(d => d.Id == id);
        if (location == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Delivery location not found.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            var orders = await _db.Orders.Where(o => o.DeliveryLocationId == id).ToListAsync();
            foreach (var order in orders)
            {
                order.DeliveryLocationName ??= location.Name;
                order.DeliveryLocationId = null;
            }

            _db.DeliveryLocations.Remove(location);
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        return NoContent();
    }

    /// <summary>Customers choose between areas of one city by name, so the names must differ.</summary>
    private async Task EnsureNameIsFreeAsync(DeliveryLocationRequest request, int? id = null)
    {
        var name = request.Name.Trim();
        var city = request.City.Trim();
        if (await _db.DeliveryLocations.AnyAsync(d => d.Id != id && d.Name == name && d.City == city))
            throw new ApiException(StatusCodes.Status409Conflict, "This city already has a delivery area with that name.");
    }
}
