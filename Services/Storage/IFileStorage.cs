namespace Rabbent.Api.Services.Storage;

public enum StorageArea
{
    /// <summary>Catalogue pictures, shown to everyone through /media/products.</summary>
    ProductImages,
    /// <summary>Payment receipts. Private: only served after an ownership or admin check.</summary>
    PaymentReceipts
}

/// <summary>Where uploaded files live. SQL Server stores only their names.</summary>
public interface IFileStorage
{
    /// <summary>Stores a new file. An existing name is never overwritten.</summary>
    Task SaveAsync(StorageArea area, string name, Stream content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Opens a file for reading, or returns null when it does not exist.</summary>
    Task<Stream?> OpenReadAsync(StorageArea area, string name, CancellationToken cancellationToken = default);

    /// <summary>Deletes a file; a missing file is not an error.</summary>
    Task DeleteAsync(StorageArea area, string name, CancellationToken cancellationToken = default);
}
