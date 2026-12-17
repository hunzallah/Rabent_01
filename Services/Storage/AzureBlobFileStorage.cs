using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Options;
using Rabbent.Api.Configuration;

namespace Rabbent.Api.Services.Storage;

/// <summary>
/// Stores files in Azure Blob Storage. Both containers stay private; the API is the only reader, so the
/// connection string never reaches a browser.
/// </summary>
public sealed class AzureBlobFileStorage : IFileStorage
{
    private readonly BlobContainerClient _images;
    private readonly BlobContainerClient _receipts;

    public AzureBlobFileStorage(IOptions<StorageOptions> options)
    {
        var service = new BlobServiceClient(options.Value.AzureConnectionString);
        _images = service.GetBlobContainerClient(options.Value.ProductImagesContainer);
        _receipts = service.GetBlobContainerClient(options.Value.ReceiptsContainer);
    }

    public async Task SaveAsync(StorageArea area, string name, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var container = ContainerFor(area);
        var upload = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All }
        };
        try
        {
            await container.GetBlobClient(Path.GetFileName(name)).UploadAsync(content, upload, cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.ErrorCode == BlobErrorCode.ContainerNotFound)
        {
            await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
            content.Position = 0;
            await container.GetBlobClient(Path.GetFileName(name)).UploadAsync(content, upload, cancellationToken);
        }
    }

    public async Task<Stream?> OpenReadAsync(StorageArea area, string name, CancellationToken cancellationToken = default)
    {
        try
        {
            return await ContainerFor(area).GetBlobClient(Path.GetFileName(name)).OpenReadAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status == StatusCodes.Status404NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(StorageArea area, string name, CancellationToken cancellationToken = default)
    {
        try
        {
            await ContainerFor(area).GetBlobClient(Path.GetFileName(name)).DeleteIfExistsAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status == StatusCodes.Status404NotFound)
        {
        }
    }

    private BlobContainerClient ContainerFor(StorageArea area) => area == StorageArea.ProductImages ? _images : _receipts;
}
