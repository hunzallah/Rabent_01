namespace Rabbent.UI.Services;

public sealed class ApiOptions
{
    public const string SectionName = "Api";

    public string BaseUrl { get; set; } = "http://localhost:5151";

    public int TimeoutSeconds { get; set; } = 30;
}
