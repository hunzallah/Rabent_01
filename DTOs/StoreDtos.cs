namespace Rabbent.Api.DTOs;

/// <summary>Public storefront settings. Everything here is visible to anonymous visitors.</summary>
public class StoreSettingsDto
{
    public WhatsAppSettingsDto WhatsApp { get; set; } = new();
    public MapSettingsDto Map { get; set; } = new();
}

public class WhatsAppSettingsDto
{
    public bool IsEnabled { get; set; }
    public string? Number { get; set; }
    public string SupportMessage { get; set; } = string.Empty;
    public string OrderMessage { get; set; } = string.Empty;
}

public class MapSettingsDto
{
    public bool IsEnabled { get; set; }
    public string? TileUrl { get; set; }
    public string? Attribution { get; set; }
    public int MaxZoom { get; set; }
    public double DefaultLatitude { get; set; }
    public double DefaultLongitude { get; set; }
    public int DefaultZoom { get; set; }
    public bool AddressLookupEnabled { get; set; }
}

public class GeocodedPlaceDto
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Formatted { get; set; } = string.Empty;
    public string? AddressLine1 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? PostalCode { get; set; }
    public string? Country { get; set; }
}
