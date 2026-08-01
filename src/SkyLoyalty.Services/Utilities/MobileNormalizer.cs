using System.Text;

namespace SkyLoyalty.Services.Utilities;

/// <summary>
/// Normalises Jordanian mobile numbers to the canonical <c>+962…</c> form.
/// Accepts inputs with spaces, dashes, leading zeroes, and Arabic-Indic digits.
/// </summary>
public static class MobileNormalizer
{
    private const string JordanCountryCode = "962";

    public static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            throw new ArgumentException("Mobile is required.", nameof(input));
        }

        var digits = ExtractDigits(input);
        if (digits.Length == 0)
        {
            throw new FormatException("Mobile contains no digits.");
        }

        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        if (digits.StartsWith("0", StringComparison.Ordinal))
        {
            digits = JordanCountryCode + digits[1..];
        }
        else if (!digits.StartsWith(JordanCountryCode, StringComparison.Ordinal))
        {
            digits = JordanCountryCode + digits;
        }

        if (digits.Length is < 11 or > 13)
        {
            throw new FormatException($"Mobile '{input}' does not look like a Jordanian number.");
        }

        return "+" + digits;
    }

    public static bool TryNormalize(string input, out string normalized)
    {
        try
        {
            normalized = Normalize(input);
            return true;
        }
        catch
        {
            normalized = string.Empty;
            return false;
        }
    }

    private static string ExtractDigits(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            // Latin digits
            if (ch is >= '0' and <= '9')
            {
                sb.Append(ch);
                continue;
            }

            // Arabic-Indic digits (U+0660..U+0669)
            if (ch is >= '٠' and <= '٩')
            {
                sb.Append((char)('0' + (ch - '٠')));
                continue;
            }

            // Extended Arabic-Indic digits (U+06F0..U+06F9)
            if (ch is >= '۰' and <= '۹')
            {
                sb.Append((char)('0' + (ch - '۰')));
                continue;
            }
        }

        return sb.ToString();
    }
}
