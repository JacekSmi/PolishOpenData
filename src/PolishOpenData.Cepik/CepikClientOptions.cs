using System;

namespace PolishOpenData.Cepik;

/// <summary>Options for the CEPiK client.</summary>
public sealed class CepikClientOptions
{
    private static readonly Uri ProductionAddress = new("https://api.cepik.gov.pl/");

    // CancellationTokenSource and Task.Delay take at most int.MaxValue milliseconds (about 24.8 days).
    private static readonly TimeSpan MaxTimer = TimeSpan.FromMilliseconds(int.MaxValue);

    /// <summary>API root. Default <c>https://api.cepik.gov.pl/</c>. Must be an absolute <c>https</c> URI.</summary>
    public Uri BaseAddress { get; set; } = ProductionAddress;

    /// <summary>Time limit of one HTTP attempt. Default 25 s.</summary>
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(25);

    /// <summary>
    /// Attempts per request after timeouts, 502/503/504 answers, connection failures and CEPiK's spurious HTTP 404
    /// <c>API-ERR-100005</c>, 1 to 5. Default 4. HTTP 429 answers
    /// do not count: they are retried until <see cref="OperationTimeout"/> (<see cref="NationalOperationTimeout"/> for a
    /// national count) ends the operation.
    /// </summary>
    public int MaxAttempts { get; set; } = 4;

    /// <summary>
    /// Delay before a retry; zero or more. Default 1 s. After HTTP 429 it doubles with each further 429 in a row, each wait
    /// at most 8 s.
    /// </summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Delay before asking for a count again; zero or more. Default 3 s.</summary>
    public TimeSpan CountRetryDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>How many times a count may be asked for, 2 to 10. Default 6.</summary>
    public int MaxCountAsks { get; set; } = 6;

    /// <summary>
    /// Time limit of one operation, retries included. Default 55 s. Time spent waiting for the process-wide gate (one CEPiK
    /// request at a time) counts against it.
    /// </summary>
    public TimeSpan OperationTimeout { get; set; } = TimeSpan.FromSeconds(55);

    /// <summary>
    /// Time limit of a national (all voivodeships) operation. Default 5 min. Time spent waiting for the process-wide gate
    /// counts against it.
    /// </summary>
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
        if (value <= TimeSpan.Zero || value > MaxTimer)
        {
            throw new ArgumentException($"CepikClientOptions.{name} must be positive and finite (at most int.MaxValue milliseconds).", name);
        }
    }

    private static void RequireNotNegative(TimeSpan value, string name)
    {
        if (value < TimeSpan.Zero || value > MaxTimer)
        {
            throw new ArgumentException($"CepikClientOptions.{name} must not be negative or infinite (at most int.MaxValue milliseconds).", name);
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
