using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rabbent.Api.DTOs;
using Rabbent.Api.Services;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/cart")]
[Authorize]
public class CartController : ControllerBase
{
    private readonly ICartService _cartService;
    private readonly ICurrentUserService _currentUser;

    public CartController(ICartService cartService, ICurrentUserService currentUser)
    {
        _cartService = cartService;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int? deliveryLocationId)
    {
        var userId = _currentUser.GetRequiredUserId();
        return Ok(await _cartService.GetCartAsync(userId, deliveryLocationId));
    }

    [HttpPost("items")]
    public async Task<IActionResult> AddItem([FromBody] AddCartItemRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        return Ok(await _cartService.AddItemAsync(userId, request));
    }

    [HttpPut("items/{id:int}")]
    public async Task<IActionResult> UpdateItem(int id, [FromBody] UpdateCartItemRequest request)
    {
        var userId = _currentUser.GetRequiredUserId();
        return Ok(await _cartService.UpdateItemAsync(userId, id, request));
    }

    [HttpDelete("items/{id:int}")]
    public async Task<IActionResult> RemoveItem(int id)
    {
        var userId = _currentUser.GetRequiredUserId();
        return Ok(await _cartService.RemoveItemAsync(userId, id));
    }

    [HttpDelete]
    public async Task<IActionResult> Clear()
    {
        var userId = _currentUser.GetRequiredUserId();
        return Ok(await _cartService.ClearAsync(userId));
    }
}
