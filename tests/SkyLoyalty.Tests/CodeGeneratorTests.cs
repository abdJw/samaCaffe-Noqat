using SkyLoyalty.Services.Utilities;

namespace SkyLoyalty.Tests;

public sealed class CodeGeneratorTests
{
    [Fact]
    public void Generated_code_has_expected_shape()
    {
        var code = CodeGenerator.NewCode();
        code.Should().StartWith("SKY-");
        code.Length.Should().Be(10);
        code[4..].Should().MatchRegex("^[A-Z2-9]{6}$");
    }

    [Fact]
    public void Generated_codes_are_distinct_at_scale()
    {
        var set = new HashSet<string>();
        for (var i = 0; i < 500; i++)
        {
            set.Add(CodeGenerator.NewCode()).Should().BeTrue();
        }
    }
}

public sealed class IdGeneratorTests
{
    [Theory]
    [InlineData(0, "C000001")]
    [InlineData(141, "C000142")]
    [InlineData(999998, "C999999")]
    public void Sequential_ids(int existingCount, string expected)
    {
        IdGenerator.NextCustomerId(existingCount).Should().Be(expected);
    }
}
