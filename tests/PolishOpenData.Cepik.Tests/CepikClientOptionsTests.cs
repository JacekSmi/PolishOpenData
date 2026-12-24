using System;
using System.Threading;

namespace PolishOpenData.Cepik.Tests;

public class CepikClientOptionsTests
{
    [Fact]
    public void Defaults_MatchTheSpec()
    {
        var o = new CepikClientOptions();
        Assert.Equal("https://api.cepik.gov.pl/", o.BaseAddress.AbsoluteUri);
        Assert.Equal(TimeSpan.FromSeconds(25), o.AttemptTimeout);
        Assert.Equal(4, o.MaxAttempts);
        Assert.Equal(TimeSpan.FromSeconds(1), o.RetryDelay);
        Assert.Equal(TimeSpan.FromSeconds(3), o.CountRetryDelay);
        Assert.Equal(6, o.MaxCountAsks);
        Assert.Equal(TimeSpan.FromSeconds(55), o.OperationTimeout);
        Assert.Equal(TimeSpan.FromMinutes(5), o.NationalOperationTimeout);
        o.Validate();
    }

    [Theory]
    [InlineData("http://api.cepik.gov.pl/")]
    [InlineData("/slowniki")]
    public void Validate_RejectsNonHttpsOrRelative(string address) =>
        Rejects(new CepikClientOptions { BaseAddress = new Uri(address, UriKind.RelativeOrAbsolute) });

    [Fact]
    public void Validate_RejectsNonPositiveOrInfiniteTimeouts()
    {
        foreach (var bad in new[] { TimeSpan.Zero, Timeout.InfiniteTimeSpan })
        {
            Rejects(new CepikClientOptions { AttemptTimeout = bad });
            Rejects(new CepikClientOptions { OperationTimeout = bad });
            Rejects(new CepikClientOptions { NationalOperationTimeout = bad });
        }
    }

    [Fact]
    public void Validate_RejectsNegativeOrInfiniteDelays()
    {
        foreach (var bad in new[] { TimeSpan.FromMilliseconds(-1), TimeSpan.FromSeconds(-2) })
        {
            Rejects(new CepikClientOptions { RetryDelay = bad });
            Rejects(new CepikClientOptions { CountRetryDelay = bad });
        }
    }

    // CancellationTokenSource and Task.Delay take at most int.MaxValue milliseconds.
    [Fact]
    public void Validate_RejectsTimeoutsAndDelaysAboveIntMaxValueMilliseconds()
    {
        foreach (var bad in new[] { TimeSpan.MaxValue, TimeSpan.FromMilliseconds(int.MaxValue + 1.0) })
        {
            Rejects(new CepikClientOptions { AttemptTimeout = bad });
            Rejects(new CepikClientOptions { OperationTimeout = bad });
            Rejects(new CepikClientOptions { NationalOperationTimeout = bad });
            Rejects(new CepikClientOptions { RetryDelay = bad });
            Rejects(new CepikClientOptions { CountRetryDelay = bad });
        }
    }

    [Fact]
    public void Validate_AcceptsIntMaxValueMilliseconds()
    {
        var max = TimeSpan.FromMilliseconds(int.MaxValue);
        new CepikClientOptions { AttemptTimeout = max, OperationTimeout = max, NationalOperationTimeout = max, RetryDelay = max, CountRetryDelay = max }.Validate();
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(6, 6)]
    [InlineData(4, 1)]
    [InlineData(4, 11)]
    public void Validate_RejectsCountsOutOfRange(int attempts, int asks) =>
        Rejects(new CepikClientOptions { MaxAttempts = attempts, MaxCountAsks = asks });

    [Theory]
    [InlineData(1, 2)]
    [InlineData(5, 10)]
    public void Validate_AcceptsEdges(int attempts, int asks) =>
        new CepikClientOptions { MaxAttempts = attempts, MaxCountAsks = asks, RetryDelay = TimeSpan.Zero, CountRetryDelay = TimeSpan.Zero }.Validate();

    private static void Rejects(CepikClientOptions options) => Assert.Throws<ArgumentException>(options.Validate);
}
