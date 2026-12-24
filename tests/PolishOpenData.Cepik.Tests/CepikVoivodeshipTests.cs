using System;

namespace PolishOpenData.Cepik.Tests;

public class CepikVoivodeshipTests
{
    [Theory]
    [InlineData("16", CepikVoivodeship.Opolskie)]
    [InlineData("XX", CepikVoivodeship.Unknown)]
    [InlineData("opolskie", CepikVoivodeship.Opolskie)]
    [InlineData("Województwo Śląskie", CepikVoivodeship.Slaskie)]
    [InlineData("slaskie", CepikVoivodeship.Slaskie)]
    [InlineData("kujawsko-pomorskie", CepikVoivodeship.KujawskoPomorskie)]
    [InlineData(" ŁÓDZKIE ", CepikVoivodeship.Lodzkie)]
    [InlineData("S\u0301la\u0328skie", CepikVoivodeship.Slaskie)]
    public void TryParse_AcceptsCodesAndNames(string text, CepikVoivodeship expected)
    {
        Assert.True(CepikVoivodeships.TryParse(text, out var v));
        Assert.Equal(expected, v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("15")]
    [InlineData("34")]
    [InlineData("mazowsze")]
    [InlineData(null)]
    public void TryParse_RejectsUnknown(string? text) => Assert.False(CepikVoivodeships.TryParse(text, out _));

    [Fact]
    public void TryParse_RejectsBrokenUnicodeWithoutThrowing()
    {
        Assert.False(CepikVoivodeships.TryParse(new string((char)0xD800, 1), out _));
        Assert.False(CepikVoivodeships.TryParse(new string((char)0xFFFE, 1), out _));
    }

    [Fact]
    public void TryParse_RoundTripsEveryCodeAndName()
    {
        foreach (var expected in CepikVoivodeships.All)
        {
            Assert.True(CepikVoivodeships.TryParse(expected.ToCode(), out var byCode));
            Assert.Equal(expected, byCode);
            Assert.True(CepikVoivodeships.TryParse(expected.PolishName(), out var byName));
            Assert.Equal(expected, byName);
        }
    }

    [Fact]
    public void ToCode_PadsAndUsesXX()
    {
        Assert.Equal("02", CepikVoivodeship.Dolnoslaskie.ToCode());
        Assert.Equal("XX", CepikVoivodeship.Unknown.ToCode());
    }

    [Fact]
    public void UndefinedValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((CepikVoivodeship)15).ToCode());
        Assert.Throws<ArgumentOutOfRangeException>(() => ((CepikVoivodeship)15).PolishName());
    }

    [Fact]
    public void All_Has17InCodeOrderWithUnknownLast()
    {
        Assert.Equal(17, CepikVoivodeships.All.Count);
        Assert.Equal(CepikVoivodeship.Dolnoslaskie, CepikVoivodeships.All[0]);
        Assert.Equal(CepikVoivodeship.Unknown, CepikVoivodeships.All[16]);
    }
}
