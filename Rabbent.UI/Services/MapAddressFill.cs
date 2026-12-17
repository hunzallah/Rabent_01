namespace Rabbent.UI.Services;

/// <summary>Fills address fields from the map without overwriting anything the customer typed.</summary>
public sealed class MapAddressFill
{
    private readonly Dictionary<string, string> _lastFromMap = [];

    public string? Apply(string field, string? current, string? fromMap)
    {
        var typedByCustomer = !string.IsNullOrWhiteSpace(current) && _lastFromMap.GetValueOrDefault(field) != current;
        if (typedByCustomer || string.IsNullOrWhiteSpace(fromMap)) return current;
        return _lastFromMap[field] = fromMap;
    }
}
