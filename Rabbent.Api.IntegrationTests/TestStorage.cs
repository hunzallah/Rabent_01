using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using Rabbent.Api.Configuration;
using Rabbent.Api.Models;
using Rabbent.Api.Services.Storage;

namespace Rabbent.Api.IntegrationTests;

internal static class TestStorage
{
    public static IFileStorage Local(IWebHostEnvironment host) => new LocalFileStorage(Options.Create(new StorageOptions()), host);

    public static DeliveryLocation FreeArea(string city) => new() { Name = $"{city} test area", City = city, DeliveryFee = 0, IsActive = true };
}

/// <summary>Runs only when RABBENT_TEST_AZURE_STORAGE points to a test account or the Azurite emulator.</summary>
public sealed class AzureStorageFactAttribute : FactAttribute
{
    public const string Variable = "RABBENT_TEST_AZURE_STORAGE";

    public AzureStorageFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to run the Azure Blob Storage test.";
    }
}
