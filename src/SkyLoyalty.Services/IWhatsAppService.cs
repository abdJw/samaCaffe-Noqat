using SkyLoyalty.Domain;

namespace SkyLoyalty.Services;

/// <summary>
/// Phase 1: opens WhatsApp with the welcome text pre-filled and puts the QR
/// on the clipboard (as both a file drop and a bitmap so any WhatsApp build
/// accepts it via Ctrl+V). Phase 2 swaps in a Meta Cloud API sender behind
/// the same interface (§11 item 1).
/// </summary>
public interface IWhatsAppService
{
    void SendWelcome(Customer customer, byte[] qrPng);

    /// <summary>
    /// Preferred overload — pass the on-disk path to the QR file so it
    /// clipboards as a file drop (WhatsApp Desktop attaches it reliably on
    /// Ctrl+V).
    /// </summary>
    void SendWelcome(Customer customer, byte[] qrPng, string? qrFilePath);
}
