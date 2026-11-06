using QRCoder;

namespace CityGuide.Web.Services;

/// <summary>Helpers for authenticator-app (TOTP) setup: key display, otpauth link and the QR image.</summary>
public static class TwoFactor
{
    public const string Issuer = "CityGuide";
    public const int RecoveryCodeCount = 10;

    /// <summary>"abcd efgh ijkl ..." so the key is easy to type by hand.</summary>
    public static string FormatKey(string key)
    {
        var k = key.Replace(" ", "").ToLowerInvariant();
        return string.Join(' ', Enumerable.Range(0, (k.Length + 3) / 4).Select(i => k.Substring(i * 4, Math.Min(4, k.Length - i * 4))));
    }

    /// <summary>The link authenticator apps read from the QR code.</summary>
    public static string OtpUri(string email, string key) =>
        $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(email)}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6";

    /// <summary>PNG of the QR code as a data: URI (the Content-Security-Policy allows data: images).</summary>
    public static string QrDataUri(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data).GetGraphic(8);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }

    /// <summary>Removes spaces and dashes people type or paste (authenticator apps show "123 456"). Not for recovery codes, which contain a dash.</summary>
    public static string CleanCode(string? code) => (code ?? "").Replace(" ", "").Replace("-", "").Trim();
}
