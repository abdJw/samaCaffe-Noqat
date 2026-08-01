using System.Globalization;
using System.Text;

namespace SkyLoyalty.Services.Utilities;

/// <summary>
/// Normalises Arabic strings for search — collapses alef variants, drops
/// diacritics, lowercases Latin. See PLAN.md §9.2 (store as typed, normalise
/// only for search).
/// </summary>
public static class ArabicSearchNormalizer
{
    public static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input.Normalize(NormalizationForm.FormD))
        {
            var uc = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (uc == UnicodeCategory.NonSpacingMark)
            {
                // Drops tashkeel / combining marks.
                continue;
            }

            var mapped = ch switch
            {
                'أ' or 'إ' or 'آ' => 'ا', // alef with hamza/madda → bare alef
                'ى' => 'ي',                          // alef maksura → yeh
                'ة' => 'ه',                          // teh marbuta  → heh (loose match)
                'ؤ' => 'و',                          // waw + hamza  → waw
                'ئ' => 'ي',                          // yeh + hamza  → yeh
                _ => ch
            };

            sb.Append(char.ToLowerInvariant(mapped));
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static bool Contains(string haystack, string needle)
        => Normalize(haystack).Contains(Normalize(needle), StringComparison.Ordinal);
}
