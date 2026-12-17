using Microsoft.Extensions.Options;
using Rabbent.Api.Configuration;

namespace Rabbent.Api.Services.Storage;

/// <summary>Stores files in a folder on this server. Use it for development, or on a host with a persistent disk.</summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _root;

    public LocalFileStorage(IOptions<StorageOptions> options, IWebHostEnvironment environment)
    {
        _root = string.IsNullOrWhiteSpace(options.Value.LocalPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data")
            : Path.GetFullPath(options.Value.LocalPath, environment.ContentRootPath);
    }

    public async Task SaveAsync(StorageArea area, string name, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var path = PathFor(area, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await content.CopyToAsync(file, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(StorageArea area, string name, CancellationToken cancellationToken = default)
    {
        var path = PathFor(area, name);
        return Task.FromResult<Stream?>(File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, useAsync: true)
            : null);
    }

    public Task DeleteAsync(StorageArea area, string name, CancellationToken cancellationToken = default)
    {
        var path = PathFor(area, name);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    // Only the last path segment is used, so a stored name can never reach outside its folder.
    private string PathFor(StorageArea area, string name) =>
        Path.Combine(_root, area == StorageArea.ProductImages ? "product-images" : "payment-receipts", Path.GetFileName(name));
}
