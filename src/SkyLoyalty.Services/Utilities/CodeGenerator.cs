using System.Security.Cryptography;
using System.Text;

namespace SkyLoyalty.Services.Utilities;

/// <summary>
/// Generates short human-readable codes like <c>SKY-7QK3M2</c>. Codes exclude
/// visually ambiguous glyphs (0/O, 1/I/L).
/// </summary>
public static class CodeGenerator
{
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private const int Length = 6;

    public static string NewCode()
    {
        Span<byte> bytes = stackalloc byte[Length];
        RandomNumberGenerator.Fill(bytes);

        var sb = new StringBuilder(Length + 4);
        sb.Append("SKY-");
        for (var i = 0; i < Length; i++)
        {
            sb.Append(Alphabet[bytes[i] % Alphabet.Length]);
        }

        return sb.ToString();
    }
}
