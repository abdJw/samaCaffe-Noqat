namespace SkyLoyalty.Services;

public interface IQrService
{
    /// <summary>
    /// Renders <paramref name="payload"/> as a PNG. See <see cref="EncodePayload"/>
    /// for what to encode.
    /// </summary>
    byte[] GeneratePng(string payload);

    /// <summary>
    /// Renders <paramref name="payload"/> as a PNG with <paramref name="logoPng"/>
    /// circle-masked in the center covering ~18% of the QR width. ECC level Q
    /// (used by both methods) tolerates ~25% erasure, so the code stays scannable.
    /// </summary>
    byte[] GenerateBrandedPng(string payload, byte[] logoPng, int pixelsPerModule = 12);

    /// <summary>
    /// Encodes a wa.me deep link back to the restaurant, per PLAN.md §7.3:
    /// <c>https://wa.me/&lt;shopNumber&gt;?text=رصيدي &lt;code&gt;</c>.
    /// Never encodes the customer's mobile.
    /// </summary>
    string EncodePayload(string customerCode, string shopWaNumber);
}
