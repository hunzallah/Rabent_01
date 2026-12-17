namespace Rabbent.UI.Services;

public static class WhatsAppLink
{
    /// <summary>Builds the official click-to-chat address. The number holds digits only, country code first.</summary>
    public static string Build(string number, string message, string? orderNumber = null) =>
        $"https://wa.me/{number}?text={Uri.EscapeDataString(message.Replace("{orderNumber}", orderNumber ?? string.Empty, StringComparison.Ordinal))}";
}
