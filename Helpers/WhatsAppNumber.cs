namespace Rabbent.Api.Helpers;

public static class WhatsAppNumber
{
    /// <summary>
    /// Returns the digits wa.me expects (country code first, no "+" or leading zeros), or null when the value
    /// is empty, a placeholder, or a local number without a country code.
    /// </summary>
    public static string? Normalize(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.StartsWith('+')) text = text[1..];
        else if (text.StartsWith("00", StringComparison.Ordinal)) text = text[2..];

        if (text.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')' or '.'))) return null;
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        // E.164: 15 digits at most and no country code starts with zero.
        return digits.Length is >= 8 and <= 15 && digits[0] != '0' ? digits : null;
    }
}
