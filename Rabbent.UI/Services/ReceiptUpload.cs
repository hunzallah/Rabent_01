using System.Net.Http.Headers;
using Microsoft.AspNetCore.Components.Forms;
using Rabbent.UI.Models;

namespace Rabbent.UI.Services;

public static class ReceiptUpload
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const string Accept = ".jpg,.jpeg,.png,.webp,.pdf,image/jpeg,image/png,image/webp,application/pdf";

    /// <summary>Returns a problem the customer can fix before sending, or null. The API repeats and extends these checks.</summary>
    public static string? Check(IBrowserFile? file)
    {
        if (file is null) return "Choose your payment receipt (JPG, PNG, WEBP, or PDF).";
        if (file.Size == 0) return "The receipt file is empty.";
        if (file.Size > MaxBytes) return "The receipt must be 5 MB or smaller.";
        if (file.Name.Length > 160) return "The receipt file name is too long. Rename the file and try again.";
        return Path.GetExtension(file.Name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".pdf"
            ? null
            : "The receipt must be a JPG, PNG, WEBP, or PDF file.";
    }

    public static async Task<OrderDetails?> SendAsync(IApiClient api, int orderId, IBrowserFile file, string reference, DateTime? transferredAtUtc)
    {
        using var content = new MultipartFormDataContent();
        await using var stream = file.OpenReadStream(MaxBytes);
        var fileContent = new StreamContent(stream);
        if (MediaTypeHeaderValue.TryParse(file.ContentType, out var contentType)) fileContent.Headers.ContentType = contentType;
        content.Add(fileContent, "receipt", file.Name);
        content.Add(new StringContent(reference), "paymentReference");
        if (transferredAtUtc.HasValue) content.Add(new StringContent(transferredAtUtc.Value.ToString("o")), "paymentTransferredAt");
        return await api.PostMultipartAsync<OrderDetails>($"api/orders/{orderId}/payment-receipt", content);
    }
}
