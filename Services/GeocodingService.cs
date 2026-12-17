using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Rabbent.Api.Configuration;
using Rabbent.Api.DTOs;
using Rabbent.Api.Middleware;

namespace Rabbent.Api.Services;

public interface IGeocodingService
{
    Task<GeocodedPlaceDto?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken);
    Task<List<GeocodedPlaceDto>> SearchAsync(string text, CancellationToken cancellationToken);
}

/// <summary>
/// Adapter for the Geoapify geocoding API. It runs on the server so the key is never sent to a browser,
/// and a provider failure only disables address suggestions, never checkout.
/// </summary>
public sealed class GeoapifyGeocodingService : IGeocodingService
{
    private readonly HttpClient _http;
    private readonly MapOptions _options;
    private readonly ILogger<GeoapifyGeocodingService> _logger;

    public GeoapifyGeocodingService(HttpClient http, IOptions<MapOptions> options, ILogger<GeoapifyGeocodingService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<GeocodedPlaceDto?> ReverseAsync(double latitude, double longitude, CancellationToken cancellationToken) =>
        (await GetAsync(string.Create(CultureInfo.InvariantCulture, $"reverse?lat={latitude}&lon={longitude}&limit=1"), cancellationToken)).FirstOrDefault();

    public Task<List<GeocodedPlaceDto>> SearchAsync(string text, CancellationToken cancellationToken)
    {
        var filter = string.IsNullOrWhiteSpace(_options.CountryCode) ? string.Empty
            : $"&filter=countrycode:{Uri.EscapeDataString(_options.CountryCode.Trim().ToLowerInvariant())}";
        return GetAsync($"search?text={Uri.EscapeDataString(text)}&limit=5{filter}", cancellationToken);
    }

    private async Task<List<GeocodedPlaceDto>> GetAsync(string query, CancellationToken cancellationToken)
    {
        if (!_options.GeocodingConfigured)
            throw new ApiException(StatusCodes.Status503ServiceUnavailable, "Address lookup is not configured. Enter the address manually.");
        try
        {
            var url = $"{_options.GeocodingBaseUrl.TrimEnd('/')}/{query}&format=json&apiKey={Uri.EscapeDataString(_options.GeocodingApiKey)}";
            using var response = await _http.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            return json.RootElement.GetProperty("results").EnumerateArray().Select(ToPlace).ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException
            || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The address is customer data and the URL holds the key, so only the kind of failure is logged.
            _logger.LogWarning("Address lookup failed: {Error} {Status}", ex.GetType().Name, (ex as HttpRequestException)?.StatusCode);
            throw new ApiException(StatusCodes.Status503ServiceUnavailable, "Address lookup is unavailable right now. Enter the address manually.");
        }
    }

    private static GeocodedPlaceDto ToPlace(JsonElement item)
    {
        string? Text(string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var street = string.Join(' ', new[] { Text("housenumber"), Text("street") }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return new GeocodedPlaceDto
        {
            Latitude = item.GetProperty("lat").GetDouble(),
            Longitude = item.GetProperty("lon").GetDouble(),
            Formatted = Text("formatted") ?? string.Empty,
            AddressLine1 = street.Length > 0 ? street : Text("address_line1"),
            City = Text("city"),
            State = Text("state"),
            PostalCode = Text("postcode"),
            Country = Text("country")
        };
    }
}
