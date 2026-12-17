namespace Rabbent.UI.Models;

public sealed class StoreSettings
{
    public WhatsAppSettings WhatsApp { get; set; } = new();
    public MapSettings Map { get; set; } = new();
}

public sealed class WhatsAppSettings
{
    public bool IsEnabled { get; set; }
    public string? Number { get; set; }
    public string SupportMessage { get; set; } = string.Empty;
    public string OrderMessage { get; set; } = string.Empty;
}

public sealed class MapSettings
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

public sealed class GeocodedPlace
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

/// <summary>A map selection. Place is null when the address at the pin is unknown; a null pin means it was removed.</summary>
public sealed record DeliveryPin(double? Latitude, double? Longitude, GeocodedPlace? Place);

public sealed class ProductPicture
{
    public int Id { get; set; }
    public string Url { get; set; } = string.Empty;
    public bool IsPrimary { get; set; }
    public bool IsUploaded { get; set; }
}
