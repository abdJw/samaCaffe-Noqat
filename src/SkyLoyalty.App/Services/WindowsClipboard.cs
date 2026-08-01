using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using WinForms = System.Windows.Forms;
using SkyLoyalty.Services;

namespace SkyLoyalty.App.Services;

/// <summary>
/// WinForms-backed clipboard so the Services project stays UI-agnostic (§7.2).
/// </summary>
public sealed class WindowsClipboard : IClipboard
{
    public void SetImagePng(byte[] pngBytes)
    {
        using var ms = new MemoryStream(pngBytes);
        using var image = Image.FromStream(ms);
        WinForms.Clipboard.SetImage(image);
    }

    public void SetImageAndFile(byte[] pngBytes, string filePath)
    {
        // Build a DataObject holding both formats.
        var data = new WinForms.DataObject();

        // 1) File drop — WhatsApp Desktop, Slack, Teams treat this as a file
        //    attachment on Ctrl+V.
        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
        {
            var files = new StringCollection { filePath };
            data.SetFileDropList(files);
        }

        // 2) Bitmap — WhatsApp Web (in a browser) and many chat apps paste
        //    from bitmap format.
        using (var ms = new MemoryStream(pngBytes))
        using (var image = Image.FromStream(ms))
        {
            data.SetImage(image);
        }

        WinForms.Clipboard.SetDataObject(data, copy: true);
    }
}
