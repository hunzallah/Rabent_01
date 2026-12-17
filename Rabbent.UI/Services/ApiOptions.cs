namespace Rabbent.UI.Services;

public sealed class ApiOptions
{
    public const string SectionName = "Api";

    public string BaseUrl { get; set; } = "http://localhost:5151";

    /// <summary>
    /// Address browsers use for uploaded pictures, when it differs from BaseUrl (for example when the web server
    /// reaches the API over a private network).
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>Turns a stored picture address into one the browser can load, with a placeholder when there is none.</summary>
    public string ImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "/_content/Rabbent.UI/images/product-placeholder.svg";
        return url.StartsWith("/media/", StringComparison.Ordinal)
            ? (string.IsNullOrWhiteSpace(PublicBaseUrl) ? BaseUrl : PublicBaseUrl).TrimEnd('/') + url
            : url;
    }
}
