namespace Rabbent.Api.Configuration;

/// <summary>WhatsApp click-to-chat. Support stays hidden until a valid number is configured.</summary>
public class WhatsAppOptions
{
    /// <summary>International number, for example "+&lt;country code&gt;&lt;number&gt;". Empty by default on purpose.</summary>
    public string SupportNumber { get; set; } = string.Empty;
    public string SupportMessage { get; set; } = "Hello RABBENT, I need help with my shopping.";
    public string OrderMessage { get; set; } = "Hello RABBENT, I need help with my order {orderNumber}.";
}

/// <summary>Delivery map. Without a tile provider the checkout uses the manual address form only.</summary>
public class MapOptions
{
    public string TileUrl { get; set; } = string.Empty;
    public string Attribution { get; set; } = string.Empty;
    /// <summary>Sent to the browser as part of the tile address. Restrict it to your own domains at the provider.</summary>
    public string TileApiKey { get; set; } = string.Empty;
    /// <summary>Used only by the API server; never sent to the browser.</summary>
    public string GeocodingApiKey { get; set; } = string.Empty;
    public string GeocodingBaseUrl { get; set; } = "https://api.geoapify.com/v1/geocode/";
    public string CountryCode { get; set; } = "pk";
    public int MaxZoom { get; set; } = 19;
    public double DefaultLatitude { get; set; } = 30.3753;
    public double DefaultLongitude { get; set; } = 69.3451;
    public int DefaultZoom { get; set; } = 5;

    public bool TilesConfigured => !string.IsNullOrWhiteSpace(TileUrl)
        && (!TileUrl.Contains("{apiKey}", StringComparison.Ordinal) || !string.IsNullOrWhiteSpace(TileApiKey));
    public bool GeocodingConfigured => !string.IsNullOrWhiteSpace(GeocodingApiKey) && !string.IsNullOrWhiteSpace(GeocodingBaseUrl);

    /// <summary>The volunteer-run OpenStreetMap servers are not a production service.</summary>
    public bool UsesPublicOpenStreetMap => new[] { TileUrl, GeocodingBaseUrl }
        .Any(url => url.Contains("openstreetmap.org", StringComparison.OrdinalIgnoreCase));
}

public class StorageOptions
{
    public const string Local = "Local";
    public const string AzureBlob = "AzureBlob";

    public string Provider { get; set; } = Local;
    /// <summary>Folder for the Local provider. Empty means App_Data under the application folder.</summary>
    public string LocalPath { get; set; } = string.Empty;
    public string AzureConnectionString { get; set; } = string.Empty;
    public string ProductImagesContainer { get; set; } = "product-images";
    public string ReceiptsContainer { get; set; } = "payment-receipts";
}
