using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using PolishOpenData.Internal;

namespace PolishOpenData.Cepik;

/// <summary>
/// Sends every CEPiK request: one at a time per process (the gate is held for the whole call, retries included), each
/// attempt with its own timeout and <c>Connection: close</c>, retrying on a fresh balancer choice after a timeout, a
/// 502/503/504, a connection failure or the spurious 404 <c>API-ERR-100005</c>, and on the same node after a 429.
/// </summary>
internal sealed class CepikTransport(HttpClient http, CepikClientOptions options, CepikClientState state)
{
    private const string Service = "CEPiK";
    private const string NotAnswering = "CEPiK is not answering; try again later.";
    private const string SpuriousNotFound = "API-ERR-100005";

    /// <summary>
    /// Returns the body of a 2xx response. The caller's token surfaces as <see cref="OperationCanceledException"/>; the
    /// operation deadline as <see cref="HttpRequestException"/> with a <see cref="TimeoutException"/> inside.
    /// </summary>
    public async Task<byte[]> GetAsync(string relativeUrl, CancellationToken callerToken, CancellationToken deadlineToken)
    {
        using var outer = CancellationTokenSource.CreateLinkedTokenSource(callerToken, deadlineToken);
        try
        {
            await state.Gate.WaitAsync(outer.Token).ConfigureAwait(false);
            try
            {
                return await SendWithRetriesAsync(relativeUrl, outer.Token).ConfigureAwait(false);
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

    private async Task<byte[]> SendWithRetriesAsync(string relativeUrl, CancellationToken outerToken)
    {
        var delay = options.RetryDelay;
        var quotaAnswers = 0;
        for (var attempt = 1; ; attempt++)
        {
            var (body, cause) = await AttemptAsync(relativeUrl, outerToken).ConfigureAwait(false);
            if (cause is null)
            {
                return body!;
            }

            // a cancelled socket can surface as HttpRequestException (as on .NET Framework): the caller or the deadline still wins
            outerToken.ThrowIfCancellationRequested();

            if (attempt >= options.MaxAttempts)
            {
                throw cause is QuotaExceededException ? cause : new HttpRequestException(NotAnswering, cause);
            }

            // RetryDelay, doubled after each 429 beyond the first (TimeSpan * int is not in netstandard2.0)
            if (cause is QuotaExceededException && quotaAnswers++ > 0)
            {
                delay += delay;
            }

            await Task.Delay(delay, outerToken).ConfigureAwait(false);
        }
    }

    // One attempt: the body of a 2xx response, or the cause of a retryable failure. Anything else is thrown.
    private async Task<(byte[]? Body, Exception? Cause)> AttemptAsync(string relativeUrl, CancellationToken outerToken)
    {
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(outerToken);
        attemptCts.CancelAfter(options.AttemptTimeout);
        var token = attemptCts.Token;
        using var request = HttpHelpers.CreateGet(new Uri(options.BaseAddress, relativeUrl));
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
        catch (Exception ex) when (IsRetryable(ex, outerToken))
        {
            return (null, Dropped(ex));
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode || status is 400 or 404 or 429)
            {
                KeepNodeCookie(response);   // the application itself answered: stay on this node
            }

            try
            {
                if (response.IsSuccessStatusCode)
                {
                    return (await response.Content.ReadBytesAsync(token).ConfigureAwait(false), null);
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
                        return (null, Dropped(rejected));   // seen live on a valid URL: treat like a 5xx
                    }

                    throw rejected;
                }
            }
            catch (Exception ex) when (IsRetryable(ex, outerToken))
            {
                return (null, Dropped(ex));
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
                return (null, Dropped(new HttpRequestException("CEPiK answered HTTP " + status + ".")));
            }

            // outside the catch above: a 500 from ThrowForStatusAsync is final, not retried
            await response.ThrowForStatusAsync(Service, outerToken).ConfigureAwait(false);
            throw new InvalidOperationException("unreachable");
        }
    }

    // Own attempt timeout (any cancellation the caller and the deadline did not ask for) or a connection failure.
    private static bool IsRetryable(Exception ex, CancellationToken outerToken) =>
        ex is OperationCanceledException ? !outerToken.IsCancellationRequested : ex is HttpRequestException or IOException;

    // A failed node: forget its cookie so the next attempt lets the balancer choose again.
    private Exception Dropped(Exception ex)
    {
        state.NodeCookie = null;
        return ex is OperationCanceledException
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
