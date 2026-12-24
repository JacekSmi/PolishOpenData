using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using PolishOpenData.Internal;

namespace PolishOpenData.Cepik;

/// <summary>
/// Sends every CEPiK request: one at a time per process (the gate is held for the whole call, retries included), each
/// attempt with its own timeout and <c>Connection: close</c>, retrying on a fresh balancer choice after a timeout, a
/// 502/503/504, a connection failure or the spurious 404 <c>API-ERR-100005</c> (at most <c>MaxAttempts</c> of those), and on
/// the same node after a 429 (until the operation deadline, with a growing wait).
/// </summary>
internal sealed class CepikTransport(HttpClient http, CepikClientOptions options, CepikClientState state)
{
    private const string Service = "CEPiK";
    private const string NotAnswering = "CEPiK is not answering; try again later.";
    private const string SpuriousNotFound = "API-ERR-100005";
    private static readonly TimeSpan MaxQuotaDelay = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Returns the body of a 2xx response. The caller's token surfaces as <see cref="OperationCanceledException"/>; the
    /// operation deadline as <see cref="QuotaExceededException"/> when the last answer was HTTP 429, otherwise as
    /// <see cref="HttpRequestException"/> with a <see cref="TimeoutException"/> inside. An HTML block page on 200 is a
    /// transient <see cref="PolishOpenDataApiException"/> with code <c>blocked</c>.
    /// </summary>
    public async Task<byte[]> GetAsync(string relativeUrl, CancellationToken callerToken, CancellationToken deadlineToken)
    {
        using var outer = CancellationTokenSource.CreateLinkedTokenSource(callerToken, deadlineToken);
        try
        {
            await state.Gate.WaitAsync(outer.Token).ConfigureAwait(false);
            try
            {
                return await SendWithRetriesAsync(relativeUrl, callerToken, outer.Token).ConfigureAwait(false);
            }
            finally
            {
                state.Gate.Release();
            }
        }
        catch (OperationCanceledException ex) when (!callerToken.IsCancellationRequested && deadlineToken.IsCancellationRequested)
        {
            throw new HttpRequestException(NotAnswering, new TimeoutException("The CEPiK operation took longer than its deadline.", ex));
        }
    }

    /// <summary>The wait after a 429: <c>RetryDelay</c>, doubled after each further 429 of the streak, at most 8 s.</summary>
    internal static TimeSpan QuotaDelay(TimeSpan? previous, TimeSpan retryDelay)
    {
        var next = previous is { } p ? p + p : retryDelay;   // TimeSpan * int is not in netstandard2.0
        return next < MaxQuotaDelay ? next : MaxQuotaDelay;
    }

    private async Task<byte[]> SendWithRetriesAsync(string relativeUrl, CancellationToken callerToken, CancellationToken outerToken)
    {
        var failures = 0;
        TimeSpan? quotaDelay = null;
        QuotaExceededException? quota = null;   // the last answer, while it was a 429
        var answered = new StrongBox<bool>();    // this attempt got a non-429 answer: a held 429 is no longer the last one
        try
        {
            while (true)
            {
                answered.Value = false;
                var (body, cause) = await AttemptAsync(relativeUrl, answered, outerToken).ConfigureAwait(false);
                if (cause is null)
                {
                    return body!;
                }

                // set first, so that a deadline that fires right after a 429 reports the 429
                quota = cause as QuotaExceededException;

                // a cancelled socket can surface as HttpRequestException (as on .NET Framework): the caller or the deadline still wins
                outerToken.ThrowIfCancellationRequested();

                TimeSpan delay;
                if (quota is not null)
                {
                    // 429 streaks last tens of seconds (28 s seen live): they do not use up MaxAttempts, the deadline ends them
                    quotaDelay = QuotaDelay(quotaDelay, options.RetryDelay);
                    delay = quotaDelay.Value;
                }
                else
                {
                    quotaDelay = null;
                    if (++failures >= options.MaxAttempts)
                    {
                        throw new HttpRequestException(NotAnswering, cause);
                    }

                    delay = options.RetryDelay;
                }

                await Task.Delay(delay, outerToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (quota is not null && !answered.Value && !callerToken.IsCancellationRequested && outerToken.IsCancellationRequested)
        {
            throw quota;
        }
    }

    // One attempt: the body of a 2xx response, or the cause of a retryable failure. Anything else is thrown.
    private async Task<(byte[]? Body, Exception? Cause)> AttemptAsync(string relativeUrl, StrongBox<bool> answered, CancellationToken outerToken)
    {
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(outerToken);
        attemptCts.CancelAfter(options.AttemptTimeout);
        var token = attemptCts.Token;
        using var request = HttpHelpers.CreateGet(new Uri(options.ResolveBaseAddress(), relativeUrl));
        request.Headers.ConnectionClose = true;
        if (state.NodeCookie is { } cookie)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsAttemptFailure(ex, token))
        {
            return (null, Failed(ex, token, outerToken));
        }

        // .NET Framework body reads ignore the token: disposing the response is what unblocks a stalled body
        using var abort = token.Register(static r => ((HttpResponseMessage)r!).Dispose(), response);
        using (response)
        {
            var status = (int)response.StatusCode;
            answered.Value = status != 429;
            if (response.IsSuccessStatusCode || status is 400 or 404 or 429)
            {
                KeepNodeCookie(response);   // the application itself answered: stay on this node
            }

            try
            {
                if (response.IsSuccessStatusCode)
                {
                    // a firewall in front of CEPiK would answer 200 with HTML (GUGiK does so to cloud runners)
                    return (await response.ReadBodyRejectingBlockPageAsync(Service, token).ConfigureAwait(false), null);
                }

                if (status is 400 or 404)
                {
                    var (error, body) = await response.ReadJsonAsync(CepikJson.Errors, Service, token).ConfigureAwait(false);
                    var first = error?.Errors?.FirstOrDefault();
                    var rejected = new PolishOpenDataApiException(
                        "CEPiK rejected the request: " + (first?.ErrorReason ?? "HTTP " + status + "."),
                        response.StatusCode,
                        first?.ErrorCode,
                        HttpHelpers.Snippet(body));
                    if (status == 404 && first?.ErrorCode == SpuriousNotFound)
                    {
                        return (null, Failed(rejected, token, outerToken));   // seen live on a valid URL: treat like a 5xx
                    }

                    throw rejected;
                }
            }
            catch (Exception ex) when (IsAttemptFailure(ex, token))
            {
                return (null, Failed(ex, token, outerToken));
            }

            if (status == 429)
            {
                return (null, new QuotaExceededException(
                    "CEPiK limits parallel connections for all its users (HTTP 429); try again in a moment.",
                    response.StatusCode,
                    null,
                    null,
                    HttpHelpers.GetRetryAfter(response)));
            }

            if (status is 502 or 503 or 504)
            {
                var message = "CEPiK answered HTTP " + status + ".";
#if NET
                return (null, Failed(new HttpRequestException(message, null, response.StatusCode), token, outerToken));
#else
                return (null, Failed(new HttpRequestException(message), token, outerToken));
#endif
            }

            try
            {
                await response.ThrowForStatusAsync(Service, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (token.IsCancellationRequested)
            {
                // only a cut body read is retried: a 500 (or other 4xx) that arrived in time is final
                return (null, Failed(ex, token, outerToken));
            }

            throw new InvalidOperationException("unreachable");
        }
    }

    // A connection failure, or anything thrown while the attempt was being cancelled (a disposed response, an aborted read).
    private static bool IsAttemptFailure(Exception ex, CancellationToken attemptToken) =>
        ex is OperationCanceledException or HttpRequestException or IOException || attemptToken.IsCancellationRequested;

    // A failed node: forget its cookie so the next attempt lets the balancer choose again. The caller's cancellation and
    // the deadline are rethrown; a cancelled attempt (own timeout) becomes a TimeoutException cause.
    private Exception Failed(Exception ex, CancellationToken attemptToken, CancellationToken outerToken)
    {
        outerToken.ThrowIfCancellationRequested();
        state.NodeCookie = null;
        return ex is OperationCanceledException || attemptToken.IsCancellationRequested
            ? new TimeoutException("CEPiK did not answer within " + options.AttemptTimeout + ".", ex)
            : ex;
    }

    private void KeepNodeCookie(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return;
        }

        foreach (var value in values)
        {
            if (value.StartsWith("BIGipServer", StringComparison.Ordinal))
            {
                var end = value.IndexOf(';');
                state.NodeCookie = (end < 0 ? value : value.Substring(0, end)).Trim();
            }
        }
    }
}
