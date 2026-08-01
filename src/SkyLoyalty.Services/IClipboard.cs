namespace SkyLoyalty.Services;

/// <summary>
/// Clipboard abstraction so the Services project stays UI-agnostic. The WPF
/// project provides a concrete implementation backed by
/// <c>System.Windows.Forms.Clipboard</c> (§7.2 flow).
/// </summary>
public interface IClipboard
{
    /// <summary>Copies raw image data (for legacy paste-as-bitmap consumers).</summary>
    void SetImagePng(byte[] pngBytes);

    /// <summary>
    /// Copies BOTH a file drop (path) and image data to the clipboard.
    /// WhatsApp Desktop pastes file drops reliably; browser-hosted WhatsApp
    /// Web pastes bitmap data. Setting both covers either target.
    /// </summary>
    void SetImageAndFile(byte[] pngBytes, string filePath);
}
