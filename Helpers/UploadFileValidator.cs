using Rabbent.Api.Middleware;

namespace Rabbent.Api.Helpers;

public sealed record ValidatedUpload(string ContentType, string Extension, string OriginalName);

/// <summary>
/// Validates uploads by their actual bytes. The browser-supplied MIME type and file name are only accepted
/// when they agree with the detected content.
/// </summary>
public static class UploadFileValidator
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

    /// <param name="file">The uploaded file.</param>
    /// <param name="label">How messages name the file, for example "receipt".</param>
    /// <param name="allowPdf">Whether a PDF is accepted besides images.</param>
    /// <param name="cancellationToken">Stops reading when the request ends.</param>
    public static async Task<ValidatedUpload> ValidateAsync(IFormFile? file, string label, bool allowPdf, CancellationToken cancellationToken = default)
    {
        var allowed = allowPdf ? "JPG, PNG, WEBP, or PDF" : "JPG, PNG, or WEBP";
        if (file is null || file.Length == 0) throw Invalid($"The {label} file is missing or empty.");
        if (file.Length > MaxBytes) throw Invalid($"The {label} file is too large (max 5 MB).");

        // Browsers may send a full client path; keep only the last segment whichever separator was used.
        var name = (file.FileName ?? string.Empty).Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..].Trim();
        if (name.Length == 0 || name.Any(char.IsControl)) throw Invalid($"The {label} file name is not valid.");
        if (name.Length > MaxFileNameLength) throw Invalid($"The {label} file name is too long (max {MaxFileNameLength} characters). Rename the file and try again.");

        var header = new byte[16];
        int read;
        await using (var stream = file.OpenReadStream())
            read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);

        var detected = Detect(header.AsSpan(0, read));
        if (detected is null || (detected == "application/pdf" && !allowPdf))
            throw Invalid($"The {label} file content is not valid. Use {allowed}.");

        if (!ExtensionsByType[detected].Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase))
            throw Invalid($"The {label} file extension does not match its content. Use {allowed}.");

        var declared = (file.ContentType ?? string.Empty).Split(';')[0].Trim();
        if (declared.Equals("image/jpg", StringComparison.OrdinalIgnoreCase)) declared = "image/jpeg";
        var declaredIsGeneric = declared.Length == 0 || declared.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase);
        if (!declaredIsGeneric && !declared.Equals(detected, StringComparison.OrdinalIgnoreCase))
            throw Invalid($"The {label} file type does not match its content. Use {allowed}.");

        return new ValidatedUpload(detected, ExtensionsByType[detected][0], name);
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
