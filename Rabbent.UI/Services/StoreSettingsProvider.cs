using Rabbent.UI.Models;

namespace Rabbent.UI.Services;

/// <summary>Loads the public store settings once. If the API cannot answer, optional features simply stay hidden.</summary>
public sealed class StoreSettingsProvider(IApiClient api)
{
    private StoreSettings? _settings;

    public async Task<StoreSettings> GetAsync()
    {
        if (_settings is not null) return _settings;
        try { return _settings = await api.GetAsync<StoreSettings>("api/store/settings") ?? new StoreSettings(); }
        catch (Exception) { return new StoreSettings(); }
    }
}
