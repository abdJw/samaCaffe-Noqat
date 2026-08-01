using System.IO;
using System.Reflection;

namespace SkyLoyalty.App.Services;

/// <summary>
/// Loads the embedded Sky logo PNG. Cached after first read.
/// Replace <c>Resources/logo.png</c> and rebuild to change the brand mark.
/// </summary>
public sealed class LogoProvider
{
    private const string ResourceName = "SkyLoyalty.App.Resources.logo.png";
    private byte[]? _cached;

    public byte[] LoadPng()
    {
        if (_cached is not null) return _cached;

        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} not found.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        _cached = ms.ToArray();
        return _cached;
    }
}
