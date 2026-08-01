using SkyLoyalty.Services.Utilities;

namespace SkyLoyalty.Tests;

public sealed class MobileNormalizerTests
{
    [Theory]
    [InlineData("0791234567", "+962791234567")]
    [InlineData("+962791234567", "+962791234567")]
    [InlineData("962791234567", "+962791234567")]
    [InlineData("00962791234567", "+962791234567")]
    [InlineData("079-123-4567", "+962791234567")]
    [InlineData("079 123 4567", "+962791234567")]
    public void Normalize_various_inputs(string input, string expected)
    {
        MobileNormalizer.Normalize(input).Should().Be(expected);
    }

    [Fact]
    public void Normalize_arabic_indic_digits()
    {
        MobileNormalizer.Normalize("٠٧٩١٢٣٤٥٦٧").Should().Be("+962791234567");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_empty_input_throws(string? input)
    {
        Action act = () => MobileNormalizer.Normalize(input!);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Normalize_no_digits_throws()
    {
        Action act = () => MobileNormalizer.Normalize("abc-def");
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void TryNormalize_returns_false_on_bad_input()
    {
        MobileNormalizer.TryNormalize("hello", out var _).Should().BeFalse();
    }
}
