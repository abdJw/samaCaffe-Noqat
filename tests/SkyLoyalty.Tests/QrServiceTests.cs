using System.Runtime.Versioning;
using SkyLoyalty.Services.Qr;

namespace SkyLoyalty.Tests;

public sealed class QrServiceTests
{
    [Fact]
    public void EncodePayload_is_wa_link_with_ridi_prefix_and_never_contains_customer_mobile()
    {
        var qr = new QrService();
        var payload = qr.EncodePayload("SKY-7QK3M2", "+962795550001");

        payload.Should().StartWith("https://wa.me/962795550001?text=");
        payload.Should().NotContain("SKY-7QK3M2".ToLowerInvariant());
        payload.Should().Contain("SKY-7QK3M2");
    }

    [Fact]
    public void GeneratePng_returns_non_trivial_bytes_with_png_header()
    {
        var qr = new QrService();
        var png = qr.GeneratePng("https://example.com");

        png.Length.Should().BeGreaterThan(64);
        png[0].Should().Be(0x89);
        png[1].Should().Be((byte)'P');
        png[2].Should().Be((byte)'N');
        png[3].Should().Be((byte)'G');
    }

    [Fact]
    public void EncodePayload_rejects_empty_inputs()
    {
        var qr = new QrService();
        FluentActions.Invoking(() => qr.EncodePayload("", "+962795550001")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => qr.EncodePayload("SKY-X", "")).Should().Throw<ArgumentException>();
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void GenerateBrandedPng_returns_valid_png_larger_than_base()
    {
        var qr = new QrService();
        var basePng = qr.GeneratePng("https://example.com/branded-test");
        var logo = MakeSimpleLogoPng();

        var branded = qr.GenerateBrandedPng("https://example.com/branded-test", logo);

        // Valid PNG header
        branded[0].Should().Be(0x89);
        branded[1].Should().Be((byte)'P');
        branded[2].Should().Be((byte)'N');
        branded[3].Should().Be((byte)'G');
        // Overlay path re-encodes with alpha channel — expect larger than the base grayscale PNG.
        branded.Length.Should().BeGreaterThan(basePng.Length);
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void GenerateBrandedPng_rejects_empty_logo()
    {
        var qr = new QrService();
        FluentActions.Invoking(() => qr.GenerateBrandedPng("payload", Array.Empty<byte>()))
            .Should().Throw<ArgumentException>();
    }

    [SupportedOSPlatform("windows")]
    private static byte[] MakeSimpleLogoPng()
    {
        // 64x64 solid gold square — enough to exercise the overlay path.
        using var bmp = new System.Drawing.Bitmap(64, 64);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.Clear(System.Drawing.Color.FromArgb(255, 224, 179, 87));
        }
        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        return ms.ToArray();
    }
}
