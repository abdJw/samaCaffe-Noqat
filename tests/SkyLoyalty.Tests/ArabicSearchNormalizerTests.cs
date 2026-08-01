using SkyLoyalty.Services.Utilities;

namespace SkyLoyalty.Tests;

public sealed class ArabicSearchNormalizerTests
{
    [Theory]
    [InlineData("أحمد", "احمد")]
    [InlineData("إبراهيم", "ابراهيم")]
    [InlineData("آمنة", "امنه")]
    [InlineData("علي", "علي")]
    public void Normalize_collapses_alef_and_teh_marbuta(string input, string needle)
    {
        ArabicSearchNormalizer.Contains(input, needle).Should().BeTrue();
    }

    [Fact]
    public void Normalize_strips_diacritics()
    {
        ArabicSearchNormalizer.Contains("مُحَمَّد", "محمد").Should().BeTrue();
    }

    [Fact]
    public void Normalize_lowercases_latin()
    {
        ArabicSearchNormalizer.Contains("Ahmed", "AHMED").Should().BeTrue();
    }
}
