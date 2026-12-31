using SmartDental.Core;

namespace Tests;

public class TextTests
{
    [Theory]
    [InlineData("70*2+10*2", 160)] [InlineData("=25+5", 30)] [InlineData("12,5", 12.5)] [InlineData("(40+5)*2", 90)] [InlineData("1 200", 1200)] [InlineData("10/4", 2.5)]
    public void Amounts(string text, double expected) { Assert.True(Text.TryAmount(text, out var v)); Assert.Equal((decimal)expected, v); }

    [Theory, InlineData("abc"), InlineData("5+"), InlineData("(5"), InlineData("5/0"), InlineData("1.2.3")]
    public void Bad_amounts(string text) => Assert.False(Text.TryAmount(text, out _));

    [Theory]
    [InlineData(0, "zéro")] [InlineData(71, "soixante et onze")] [InlineData(80, "quatre-vingts")] [InlineData(81, "quatre-vingt-un")] [InlineData(91, "quatre-vingt-onze")]
    [InlineData(200, "deux cents")] [InlineData(351, "trois cent cinquante et un")] [InlineData(1000, "mille")] [InlineData(1476, "mille quatre cent soixante-seize")]
    [InlineData(80000, "quatre-vingt mille")] [InlineData(2200080, "deux millions deux cent mille quatre-vingts")]
    public void Words(int n, string expected) => Assert.Equal(expected, Text.Words(n));

    [Fact]
    public void Dinars() => Assert.Equal("quatre cent trente-six dinars 500 millimes", Text.Dinars(436.5m));

    [Theory, InlineData("5", "2026-08-05"), InlineData("26/7", "2026-07-26"), InlineData("29/12/25", "2025-12-29"), InlineData("", null)]
    public void Dates(string text, string? expected)
    {
        Assert.True(Text.TryDate(text, 2026, 8, out var d));
        Assert.Equal(expected, d?.ToString("yyyy-MM-dd"));
    }

    [Theory, InlineData("32"), InlineData("31/02"), InlineData("x")]
    public void Bad_dates(string text) => Assert.False(Text.TryDate(text, 2026, 8, out _));

    [Fact]
    public void Money() { Assert.Equal("1\u00a0840", Text.Money(1840)); Assert.Equal("12,500", Text.Money(12.5m)); }
}
