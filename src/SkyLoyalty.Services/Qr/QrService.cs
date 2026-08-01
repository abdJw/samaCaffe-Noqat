using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using QRCoder;

namespace SkyLoyalty.Services.Qr;

public sealed class QrService : IQrService
{
    /// <summary>
    /// Never encodes the customer's mobile — the QR is a wa.me link back to
    /// the shop, per PLAN.md §7.3.
    /// </summary>
    public string EncodePayload(string customerCode, string shopWaNumber)
    {
        if (string.IsNullOrWhiteSpace(customerCode))
        {
            throw new ArgumentException("Customer code is required.", nameof(customerCode));
        }

        if (string.IsNullOrWhiteSpace(shopWaNumber))
        {
            throw new ArgumentException("Shop WhatsApp number is required.", nameof(shopWaNumber));
        }

        var digits = shopWaNumber.TrimStart('+').Replace(" ", string.Empty);
        var text = $"رصيدي {customerCode}";
        return $"https://wa.me/{digits}?text={Uri.EscapeDataString(text)}";
    }

    public byte[] GeneratePng(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("Payload is required.", nameof(payload));
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        using var png = new PngByteQRCode(data);
        return png.GetGraphic(pixelsPerModule: 12);
    }

    [SupportedOSPlatform("windows")]
    public byte[] GenerateBrandedPng(string payload, byte[] logoPng, int pixelsPerModule = 12)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("Payload is required.", nameof(payload));
        }
        if (logoPng is null || logoPng.Length == 0)
        {
            throw new ArgumentException("Logo bytes are required.", nameof(logoPng));
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        using var codePng = new PngByteQRCode(data);
        var basePng = codePng.GetGraphic(pixelsPerModule);

        using var baseStream = new MemoryStream(basePng);
        using var baseBitmap = new Bitmap(baseStream);
        using var canvas = new Bitmap(baseBitmap.Width, baseBitmap.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(canvas))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(baseBitmap, 0, 0, canvas.Width, canvas.Height);

            using var logoStream = new MemoryStream(logoPng);
            using var logo = new Bitmap(logoStream);

            // Logo covers ~22% of the QR width (ECC Q tolerates ~25% erasure).
            var logoSize = (int)Math.Round(canvas.Width * 0.22);
            var logoX = (canvas.Width - logoSize) / 2;
            var logoY = (canvas.Height - logoSize) / 2;
            var logoRect = new Rectangle(logoX, logoY, logoSize, logoSize);

            // White circular backing so the logo doesn't visually collide with modules.
            var backingSize = (int)Math.Round(logoSize * 1.15);
            var backingRect = new Rectangle(
                (canvas.Width - backingSize) / 2,
                (canvas.Height - backingSize) / 2,
                backingSize,
                backingSize);
            g.FillEllipse(Brushes.White, backingRect);

            // Circle-mask the logo so it fits inside the backing.
            using var clipPath = new GraphicsPath();
            clipPath.AddEllipse(logoRect);
            g.SetClip(clipPath);
            g.DrawImage(logo, logoRect);
            g.ResetClip();
        }

        using var outStream = new MemoryStream();
        canvas.Save(outStream, ImageFormat.Png);
        return outStream.ToArray();
    }
}
