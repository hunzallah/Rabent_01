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
[Route("api/banners")]
public class BannersController : ControllerBase
{
    private readonly AppDbContext _db;

    public BannersController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetAll([FromQuery] bool includeInactive = false)
    {
        var canSeeInactive = includeInactive && User.IsInRole(Roles.Admin);

        var query = _db.Banners.AsNoTracking().AsQueryable();
        if (!canSeeInactive)
        {
            query = query.Where(b => b.IsActive);
        }

        var banners = await query.OrderBy(b => b.DisplayOrder).ThenBy(b => b.Id).ToListAsync();
        return Ok(banners.Select(DtoMapper.ToDto).ToList());
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetById(int id)
    {
        var banner = await _db.Banners.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id);
        if (banner == null || (!banner.IsActive && !User.IsInRole(Roles.Admin)))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Banner not found.");
        }

        return Ok(DtoMapper.ToDto(banner));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create([FromBody] BannerRequest request)
    {
        var banner = new Banner
        {
            Title = request.Title.Trim(),
            ImageUrl = request.ImageUrl.Trim(),
            LinkUrl = request.LinkUrl?.Trim(),
            DisplayOrder = request.DisplayOrder,
            IsActive = request.IsActive
        };

        _db.Banners.Add(banner);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = banner.Id }, DtoMapper.ToDto(banner));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Update(int id, [FromBody] BannerRequest request)
    {
        var banner = await _db.Banners.FirstOrDefaultAsync(b => b.Id == id);
        if (banner == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Banner not found.");
        }

        banner.Title = request.Title.Trim();
        banner.ImageUrl = request.ImageUrl.Trim();
        banner.LinkUrl = request.LinkUrl?.Trim();
        banner.DisplayOrder = request.DisplayOrder;
        banner.IsActive = request.IsActive;

        await _db.SaveChangesAsync();
        return Ok(DtoMapper.ToDto(banner));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var banner = await _db.Banners.FirstOrDefaultAsync(b => b.Id == id);
        if (banner == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Banner not found.");
        }

        _db.Banners.Remove(banner);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
