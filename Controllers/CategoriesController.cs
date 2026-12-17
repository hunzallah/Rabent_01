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
[Route("api/categories")]
public class CategoriesController : ControllerBase
{
    private readonly AppDbContext _db;

    public CategoriesController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetAll([FromQuery] bool includeInactive = false)
    {
        var canSeeInactive = includeInactive && User.IsInRole(Roles.Admin);

        var query = _db.Categories.AsNoTracking().Include(c => c.Products).AsQueryable();
        if (!canSeeInactive)
        {
            query = query.Where(c => c.IsActive);
        }

        var categories = await query.OrderBy(c => c.Name).ToListAsync();
        return Ok(categories.Select(DtoMapper.ToDto).ToList());
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetById(int id)
    {
        var category = await _db.Categories.AsNoTracking().Include(c => c.Products).FirstOrDefaultAsync(c => c.Id == id);
        if (category == null || (!category.IsActive && !User.IsInRole(Roles.Admin)))
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Category not found.");
        }

        return Ok(DtoMapper.ToDto(category));
    }

    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create([FromBody] CategoryRequest request)
    {
        var name = request.Name.Trim();
        if (await _db.Categories.AnyAsync(c => c.Name == name))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "A category with this name already exists.");
        }

        var category = new Category
        {
            Name = name,
            Description = request.Description?.Trim(),
            ImageUrl = request.ImageUrl?.Trim(),
            IsActive = request.IsActive
        };

        _db.Categories.Add(category);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = category.Id }, DtoMapper.ToDto(category));
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Update(int id, [FromBody] CategoryRequest request)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id);
        if (category == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Category not found.");
        }

        var name = request.Name.Trim();
        if (await _db.Categories.AnyAsync(c => c.Name == name && c.Id != id))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "A category with this name already exists.");
        }

        category.Name = name;
        category.Description = request.Description?.Trim();
        category.ImageUrl = request.ImageUrl?.Trim();
        category.IsActive = request.IsActive;

        await _db.SaveChangesAsync();
        return Ok(DtoMapper.ToDto(category));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var category = await _db.Categories.FirstOrDefaultAsync(c => c.Id == id);
        if (category == null)
        {
            throw new ApiException(StatusCodes.Status404NotFound, "Category not found.");
        }

        var hasProducts = await _db.Products.AnyAsync(p => p.CategoryId == id);
        if (hasProducts)
        {
            throw new ApiException(StatusCodes.Status409Conflict,
                "This category contains products. Move or delete the products before deleting the category.");
        }

        _db.Categories.Remove(category);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
