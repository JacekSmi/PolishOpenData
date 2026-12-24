using System;

namespace PolishOpenData.Cepik;

/// <summary>Options for the CEPiK client.</summary>
public sealed class CepikClientOptions
{
    private static readonly Uri ProductionAddress = new("https://api.cepik.gov.pl/");

    /// <summary>API root. Default <c>https://api.cepik.gov.pl/</c>. Must be an absolute <c>https</c> URI.</summary>
    public Uri BaseAddress { get; set; } = ProductionAddress;

    /// <summary>Time limit of one HTTP attempt. Default 25 s.</summary>
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(25);

    /// <summary>Attempts per request, 1 to 5. Default 4.</summary>
    public int MaxAttempts { get; set; } = 4;

    /// <summary>Delay before a retry; zero or more. Default 1 s.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Delay before asking for a count again; zero or more. Default 3 s.</summary>
    public TimeSpan CountRetryDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>How many times a count may be asked for, 2 to 10. Default 6.</summary>
    public int MaxCountAsks { get; set; } = 6;

    /// <summary>Time limit of one operation, retries included. Default 55 s.</summary>
    public TimeSpan OperationTimeout { get; set; } = TimeSpan.FromSeconds(55);

    /// <summary>Time limit of a national (all voivodeships) operation. Default 5 min.</summary>
    public TimeSpan NationalOperationTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The base address with a trailing slash, so relative URLs keep its last path segment.</summary>
    internal Uri ResolveBaseAddress() =>
        BaseAddress.AbsoluteUri.EndsWith('/') ? BaseAddress : new Uri(BaseAddress.AbsoluteUri + "/");

    internal void Validate()
    {
        if (BaseAddress is null || !BaseAddress.IsAbsoluteUri || BaseAddress.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("CepikClientOptions.BaseAddress must be an absolute https URI.", nameof(BaseAddress));
        }

        // Timeout.InfiniteTimeSpan is -1 ms, so the sign checks reject it too.
        RequirePositive(AttemptTimeout, nameof(AttemptTimeout));
        RequirePositive(OperationTimeout, nameof(OperationTimeout));
        RequirePositive(NationalOperationTimeout, nameof(NationalOperationTimeout));
        RequireNotNegative(RetryDelay, nameof(RetryDelay));
        RequireNotNegative(CountRetryDelay, nameof(CountRetryDelay));
        RequireRange(MaxAttempts, 1, 5, nameof(MaxAttempts));
        RequireRange(MaxCountAsks, 2, 10, nameof(MaxCountAsks));
    }

    private static void RequirePositive(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentException($"CepikClientOptions.{name} must be positive and finite.", name);
        }
    }

    private static void RequireNotNegative(TimeSpan value, string name)
    {
        if (value < TimeSpan.Zero)
        {
            throw new ArgumentException($"CepikClientOptions.{name} must not be negative or infinite.", name);
        }
    }

    private static void RequireRange(int value, int min, int max, string name)
    {
        if (value < min || value > max)
        {
            throw new ArgumentException($"CepikClientOptions.{name} must be between {min} and {max}.", name);
        }
    }
}
