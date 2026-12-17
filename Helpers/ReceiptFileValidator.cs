using Rabbent.Api.Middleware;

namespace Rabbent.Api.Helpers;

public sealed record ValidatedReceipt(string ContentType, string Extension, string OriginalName);

/// <summary>
/// Validates payment receipts by their actual bytes. The browser-supplied MIME type and file name are
/// only accepted when they agree with the detected content.
/// </summary>
public static class ReceiptFileValidator
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MaxFileNameLength = 160;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly Dictionary<string, string[]> ExtensionsByType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/png"] = [".png"],
        ["image/webp"] = [".webp"],
        ["application/pdf"] = [".pdf"]
    };

    public static async Task<ValidatedReceipt> ValidateAsync(IFormFile? file, CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0) throw Invalid("A receipt file is required.");
        if (file.Length > MaxBytes) throw Invalid("Receipt file is too large (max 5 MB).");

        // Browsers may send a full client path; keep only the last segment whichever separator was used.
        var name = (file.FileName ?? string.Empty).Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..].Trim();
        if (name.Length == 0 || name.Any(char.IsControl)) throw Invalid("The receipt file name is not valid.");
        if (name.Length > MaxFileNameLength) throw Invalid($"The receipt file name is too long (max {MaxFileNameLength} characters). Rename the file and try again.");

        var header = new byte[16];
        int read;
        await using (var stream = file.OpenReadStream())
            read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);

        var detected = Detect(header.AsSpan(0, read))
            ?? throw Invalid("The file content is not a valid JPG, PNG, WEBP image, or PDF.");

        var extension = Path.GetExtension(name);
        if (!ExtensionsByType[detected].Contains(extension, StringComparer.OrdinalIgnoreCase))
            throw Invalid("The receipt file extension does not match its content. Use JPG, PNG, WEBP, or PDF.");

        var declared = (file.ContentType ?? string.Empty).Split(';')[0].Trim();
        if (declared.Equals("image/jpg", StringComparison.OrdinalIgnoreCase)) declared = "image/jpeg";
        var declaredIsGeneric = declared.Length == 0 || declared.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase);
        if (!declaredIsGeneric && !declared.Equals(detected, StringComparison.OrdinalIgnoreCase))
            throw Invalid("The receipt file type does not match its content. Use JPG, PNG, WEBP, or PDF.");

        return new ValidatedReceipt(detected, ExtensionsByType[detected][0], name);
    }

    private static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) return "image/jpeg";
        if (header.Length >= 16 && header.StartsWith(PngSignature) && header.Slice(12, 4).SequenceEqual("IHDR"u8)) return "image/png";
        if (header.Length >= 12 && header.StartsWith("RIFF"u8) && header.Slice(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        if (header.StartsWith("%PDF-"u8)) return "application/pdf";
        return null;
    }

    private static ApiException Invalid(string message) => new(StatusCodes.Status400BadRequest, message);
}
