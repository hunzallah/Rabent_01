using Rabbent.Api.Configuration;

namespace Rabbent.Api.Services.Storage;

public static class StorageRegistration
{
    /// <summary>Picks the storage provider from configuration and refuses to start with an incomplete one.</summary>
    public static IServiceCollection AddFileStorage(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection("Storage");
        services.Configure<StorageOptions>(section);
        var options = section.Get<StorageOptions>() ?? new StorageOptions();

        if (options.Provider.Equals(StorageOptions.Local, StringComparison.OrdinalIgnoreCase))
            return services.AddSingleton<IFileStorage, LocalFileStorage>();

        if (options.Provider.Equals(StorageOptions.AzureBlob, StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(options.AzureConnectionString))
                throw new InvalidOperationException("Storage:Provider is AzureBlob but Storage:AzureConnectionString is empty. Set the Storage__AzureConnectionString secret.");
            return services.AddSingleton<IFileStorage, AzureBlobFileStorage>();
        }

        throw new InvalidOperationException($"Storage:Provider '{options.Provider}' is not supported. Use Local or AzureBlob.");
    }
}
