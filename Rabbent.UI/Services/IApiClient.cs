namespace Rabbent.UI.Services;

public interface IApiClient
{
    Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken = default);

    Task<TResponse?> PostAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken cancellationToken = default);

    Task<TResponse?> PutAsync<TRequest, TResponse>(string path, TRequest body, CancellationToken cancellationToken = default);

    Task PostAsync<TRequest>(string path, TRequest body, CancellationToken cancellationToken = default);

    Task PutAsync<TRequest>(string path, TRequest body, CancellationToken cancellationToken = default);

    Task DeleteAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Deletes and reads the response body.</summary>
    Task<TResponse?> DeleteAsync<TResponse>(string path, CancellationToken cancellationToken = default);

    Task<TResponse?> PutMultipartAsync<TResponse>(string path, MultipartFormDataContent content, CancellationToken cancellationToken = default);
    Task<TResponse?> PostMultipartAsync<TResponse>(string path, MultipartFormDataContent content, CancellationToken cancellationToken = default);
    Task<(byte[] Content, string ContentType, string? FileName)> GetBytesAsync(string path, CancellationToken cancellationToken = default);
}
