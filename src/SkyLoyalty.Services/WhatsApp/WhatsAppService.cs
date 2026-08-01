using System.Diagnostics;
using SkyLoyalty.Domain;

namespace SkyLoyalty.Services.WhatsApp;

/// <summary>
/// Phase 1 deep-link + clipboard flow (PLAN.md §7.2). Puts the QR on the
/// clipboard (as both a file drop and a bitmap so any WhatsApp build will
/// accept a Ctrl+V paste), and opens WhatsApp with the welcome text
/// pre-filled. The cashier finishes with Enter → Ctrl+V → Enter.
/// </summary>
public sealed class WhatsAppService : IWhatsAppService
{
    private readonly IClipboard _clipboard;

    public WhatsAppService(IClipboard clipboard)
    {
        _clipboard = clipboard;
    }

    public void SendWelcome(Customer customer, byte[] qrPng)
        => SendWelcome(customer, qrPng, qrFilePath: null);

    public void SendWelcome(Customer customer, byte[] qrPng, string? qrFilePath)
    {
        if (customer is null) throw new ArgumentNullException(nameof(customer));
        if (qrPng is null || qrPng.Length == 0)
        {
            throw new ArgumentException("QR PNG is empty.", nameof(qrPng));
        }

        // Prefer the file-drop clipboard path — WhatsApp Desktop treats it
        // as a proper attachment. Falls back to bitmap-only if no path was
        // provided.
        if (!string.IsNullOrEmpty(qrFilePath))
        {
            _clipboard.SetImageAndFile(qrPng, qrFilePath!);
        }
        else
        {
            _clipboard.SetImagePng(qrPng);
        }

        var text = string.Join("\n",
            "أهلاً بك في سكاي كافيه ومطعم ☕",
            "تم تسجيلك في برنامج النقاط.",
            $"رمز العميل الخاص بك: {customer.Code}",
            "احتفظ بصورة الباركود لاستخدامها عند كل زيارة.");

        var mobileDigits = customer.Mobile.TrimStart('+').Replace(" ", string.Empty);
        var escapedText = Uri.EscapeDataString(text);

        // Try WhatsApp Desktop first via the whatsapp:// protocol scheme —
        // this bypasses the browser round-trip that makes Ctrl+V paste
        // unreliable. Falls back to the wa.me universal link.
        var appUrl = $"whatsapp://send?phone={mobileDigits}&text={escapedText}";
        var webUrl = $"https://wa.me/{mobileDigits}?text={escapedText}";

        if (!TryOpen(appUrl))
        {
            TryOpen(webUrl);
        }
    }

    private static bool TryOpen(string url)
    {
        try
        {
            var psi = new ProcessStartInfo(url) { UseShellExecute = true };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
