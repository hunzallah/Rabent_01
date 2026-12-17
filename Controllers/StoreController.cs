using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Rabbent.Api.Configuration;
using Rabbent.Api.DTOs;
using Rabbent.Api.Helpers;
using Rabbent.Api.Services;

namespace Rabbent.Api.Controllers;

[ApiController]
[Route("api/store")]
public class StoreController : ControllerBase
{
    private readonly WhatsAppOptions _whatsApp;
    private readonly MapOptions _map;
    private readonly IGeocodingService _geocoding;

    public StoreController(IOptions<WhatsAppOptions> whatsApp, IOptions<MapOptions> map, IGeocodingService geocoding)
    {
        _whatsApp = whatsApp.Value;
        _map = map.Value;
        _geocoding = geocoding;
    }

    [HttpGet("settings")]
    [AllowAnonymous]
    public IActionResult GetSettings()
    {
        var number = WhatsAppNumber.Normalize(_whatsApp.SupportNumber);
        return Ok(new StoreSettingsDto
        {
            WhatsApp = new WhatsAppSettingsDto
            {
                IsEnabled = number is not null,
                Number = number,
                SupportMessage = _whatsApp.SupportMessage,
                OrderMessage = _whatsApp.OrderMessage
            },
            Map = new MapSettingsDto
            {
                IsEnabled = _map.TilesConfigured,
                TileUrl = _map.TilesConfigured ? _map.TileUrl.Replace("{apiKey}", Uri.EscapeDataString(_map.TileApiKey), StringComparison.Ordinal) : null,
                Attribution = _map.TilesConfigured ? _map.Attribution : null,
                MaxZoom = _map.MaxZoom,
                DefaultLatitude = _map.DefaultLatitude,
                DefaultLongitude = _map.DefaultLongitude,
                DefaultZoom = _map.DefaultZoom,
                AddressLookupEnabled = _map.GeocodingConfigured
            }
        });
    }

    /// <summary>Finds the address at a map pin. Signed-in customers only, because each call uses the provider quota.</summary>
    [HttpGet("geocode/reverse")]
    [Authorize]
    [EnableRateLimiting("Geocoding")]
    public async Task<IActionResult> Reverse([FromQuery, Range(-90, 90)] double latitude, [FromQuery, Range(-180, 180)] double longitude, CancellationToken cancellationToken)
    {
        var place = await _geocoding.ReverseAsync(latitude, longitude, cancellationToken);
        return place is null ? NoContent() : Ok(place);
    }

    [HttpGet("geocode/search")]
    [Authorize]
    [EnableRateLimiting("Geocoding")]
    public async Task<IActionResult> Search([FromQuery, Required, StringLength(200, MinimumLength = 3)] string text, CancellationToken cancellationToken) =>
        Ok(await _geocoding.SearchAsync(text.Trim(), cancellationToken));
}
