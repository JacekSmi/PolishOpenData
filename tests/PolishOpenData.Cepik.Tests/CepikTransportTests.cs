using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PolishOpenData.Tests.Shared;

namespace PolishOpenData.Cepik.Tests;

public class CepikTransportTests
{
    private const string Url = "pojazdy?wojewodztwo=16";
    private const string NodeCookie = "BIGipServer~x=abc";
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

    // A long attempt timeout unless the test is about the timeout, so a slow (cold net472) run never adds an attempt.
    private static CepikClientOptions Options(TimeSpan? attemptTimeout = null) => new()
    {
        AttemptTimeout = attemptTimeout ?? TimeSpan.FromSeconds(30),
        RetryDelay = TimeSpan.Zero,
        MaxAttempts = 3,
        OperationTimeout = TimeSpan.FromMinutes(5),
    };

    private static (CepikTransport Transport, AsyncHandler Handler, CepikClientState State) Create(
        Func<int, CancellationToken, Task<HttpResponseMessage>> respond, TimeSpan? attemptTimeout = null, string? cookie = null)
    {
        var handler = new AsyncHandler(respond);
        var state = new CepikClientState { NodeCookie = cookie };
        return (new CepikTransport(new HttpClient(handler), Options(attemptTimeout), state), handler, state);
    }

    private static Task<HttpResponseMessage> Ok(string body = "{\"data\":[]}") =>
        Task.FromResult(StubHttpMessageHandler.Json(HttpStatusCode.OK, body));

    private static Task<HttpResponseMessage> Status(int status, string fixture) =>
        Task.FromResult(StubHttpMessageHandler.FromFixture((HttpStatusCode)status, fixture));

    private static Task<HttpResponseMessage> Error(int status, string code) =>
        Task.FromResult(StubHttpMessageHandler.Json((HttpStatusCode)status, "{\"errors\":[{\"error-reason\":\"Brak metody.\",\"error-code\":\"" + code + "\"}]}"));

    private static HttpResponseMessage WithCookie(HttpResponseMessage response, string setCookie)
    {
        response.Headers.TryAddWithoutValidation("Set-Cookie", setCookie);
        return response;
    }

    private static async Task<HttpResponseMessage> Hang(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("unreachable");
    }

    [Fact]
    public async Task Ok_ReturnsBodyAndSendsConnectionClose()
    {
        var (transport, handler, _) = Create((_, _) => Ok("{\"x\":1}"));

        var body = await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal("{\"x\":1}", Encoding.UTF8.GetString(body));
        var request = Assert.Single(handler.Requests);
        Assert.Equal(new Uri("https://api.cepik.gov.pl/pojazdy?wojewodztwo=16"), request.Uri);
        Assert.True(request.ConnectionClose);
        Assert.Equal("application/json", request.Accept);
        Assert.Null(request.Cookie);
    }

    [Fact]
    public async Task SetCookieOnSuccess_IsSentOnTheNextRequest()
    {
        var (transport, handler, _) = Create(async (n, _) => n == 1 ? WithCookie(await Ok(), "BIGipServer~x=abc; path=/") : await Ok());

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);
        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Null(handler.Requests[0].Cookie);
        Assert.Equal(NodeCookie, handler.Requests[1].Cookie);
    }

    [Fact]
    public async Task NonBigIpCookie_IsIgnored()
    {
        var (transport, handler, _) = Create(async (_, _) => WithCookie(await Ok(), "session=1; path=/"));

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);
        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Null(handler.Requests[1].Cookie);
    }

    [Fact]
    public async Task AttemptTimeout_ThenSuccess_RetriesWithoutCookie()
    {
        var (transport, handler, _) = Create((n, ct) => n == 1 ? Hang(ct) : Ok(), Short, NodeCookie);

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(NodeCookie, handler.Requests[0].Cookie);
        Assert.Null(handler.Requests[1].Cookie);
    }

    [Fact]
    public async Task Gateway504_ThenSuccess_DropsCookie()
    {
        var (transport, handler, state) = Create((n, _) => n == 1 ? Status(504, "cepik/error-504.json") : Ok(), cookie: NodeCookie);

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Null(handler.Requests[1].Cookie);
        Assert.Null(state.NodeCookie);
    }

    [Fact]
    public async Task ConnectionFailure_ThenSuccess_DropsCookie()
    {
        var (transport, handler, _) = Create((n, _) => n == 1 ? Task.FromException<HttpResponseMessage>(new HttpRequestException("reset")) : Ok(), cookie: NodeCookie);

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Null(handler.Requests[1].Cookie);
    }

    [Fact]
    public async Task TooManyRequests_KeepsCookieAndRetries()
    {
        var (transport, handler, _) = Create((n, _) => n == 1 ? Status(429, "cepik/error-429.json") : Ok(), cookie: NodeCookie);

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(NodeCookie, handler.Requests[1].Cookie);
    }

    [Fact]
    public async Task TooManyRequests_Always_ThrowsQuotaExceeded()
    {
        var (transport, handler, _) = Create((_, _) => Status(429, "cepik/error-429.json"));

        var ex = await Assert.ThrowsAsync<QuotaExceededException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal((HttpStatusCode)429, ex.StatusCode);
        Assert.Contains("parallel connections", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Timeouts_Always_ThrowHttpRequestExceptionSayingNotAnswering()
    {
        var (transport, handler, _) = Create((_, ct) => Hang(ct), Short);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Contains("CEPiK is not answering", ex.Message, StringComparison.Ordinal);
        Assert.IsType<TimeoutException>(ex.InnerException);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Gateway504_Always_ThrowsHttpRequestException()
    {
        var (transport, handler, _) = Create((_, _) => Status(504, "cepik/error-504.json"));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Contains("CEPiK is not answering", ex.Message, StringComparison.Ordinal);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task InternalServerError_IsNotRetried()
    {
        var (transport, handler, _) = Create((_, _) => Status(500, "cepik/error-504.json"));

        await Assert.ThrowsAsync<HttpRequestException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task BadRequest_ThrowsApiExceptionWithCodeAndReason_NoRetry()
    {
        var (transport, handler, _) = Create((_, _) => Status(400, "cepik/error-limit-400.json"));

        var ex = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Single(handler.Requests);
        Assert.Equal("API-ERR-100002", ex.ErrorCode);
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.False(ex.IsTransient);
        Assert.StartsWith("CEPiK rejected the request: Parametry: limit", ex.Message, StringComparison.Ordinal);
        Assert.StartsWith("{\"errors\":", ex.ResponseSnippet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BadRequest_NotJson_ThrowsUnreadableResponse()
    {
        var (transport, _, _) = Create((_, _) => Task.FromResult(StubHttpMessageHandler.Html(HttpStatusCode.BadRequest, "<html>bad</html>")));

        var ex = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Null(ex.ErrorCode);
        Assert.Equal("<html>bad</html>", ex.ResponseSnippet);
        Assert.IsAssignableFrom<System.Text.Json.JsonException>(ex.InnerException);
    }

    [Fact]
    public async Task NotFound_ThrowsApiException_NoRetry()
    {
        var (transport, handler, _) = Create((_, _) => Error(404, "API-ERR-100004"));

        var ex = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Single(handler.Requests);
        Assert.Equal("API-ERR-100004", ex.ErrorCode);
        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
    }

    [Fact]
    public async Task NotFound100005_IsRetried()
    {
        // the spurious 404 sets a cookie: it must still be dropped, like after a 5xx
        var (transport, handler, state) = Create(async (n, _) => n == 1 ? WithCookie(await Error(404, "API-ERR-100005"), "BIGipServer~x=bad; path=/") : await Ok());

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Null(handler.Requests[1].Cookie);
        Assert.Null(state.NodeCookie);
    }

    [Fact]
    public async Task NotFound100005_Always_ThrowsHttpRequestException()
    {
        var (transport, handler, _) = Create((_, _) => Error(404, "API-ERR-100005"));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Contains("CEPiK is not answering", ex.Message, StringComparison.Ordinal);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task DeadlineExpires_DuringRetries_ThrowsHttpRequestExceptionWithTimeoutInside()
    {
        using var deadline = new CancellationTokenSource();
        var secondArrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, handler, _) = Create((n, ct) =>
        {
            if (n == 1)
            {
                return Status(504, "cepik/error-504.json");
            }

            secondArrived.TrySetResult(true);
            return Hang(ct);
        });

        var call = transport.GetAsync(Url, CancellationToken.None, deadline.Token);
        await secondArrived.Task;
        deadline.Cancel();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => call);
        Assert.Contains("CEPiK is not answering", ex.Message, StringComparison.Ordinal);
        Assert.IsType<TimeoutException>(ex.InnerException);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task CallerCancellation_IsNotRetriedOrWrapped()
    {
        using var caller = new CancellationTokenSource();
        var arrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, handler, _) = Create((_, ct) =>
        {
            arrived.TrySetResult(true);
            return Hang(ct);
        });

        var call = transport.GetAsync(Url, caller.Token, CancellationToken.None);
        await arrived.Task;
        caller.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task CallerCancellation_OnTheLastAttempt_IsNotWrapped()
    {
        // a cancelled socket may surface as HttpRequestException, not as OperationCanceledException
        using var caller = new CancellationTokenSource();
        var (transport, handler, _) = Create((n, _) =>
        {
            if (n == 3)
            {
                caller.Cancel();
            }

            return Task.FromException<HttpResponseMessage>(new HttpRequestException("reset"));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.GetAsync(Url, caller.Token, CancellationToken.None));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Gate_SerialisesConcurrentCalls()
    {
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, handler, _) = Create(async (_, _) =>
        {
            await release.Task;
            return await Ok();
        });

        var first = transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);
        var second = transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);
        Assert.Single(handler.Requests);
        release.SetResult(true);
        await Task.WhenAll(first, second);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(1, handler.MaxConcurrency);
    }

    [Fact]
    public async Task DeadlineExpires_WhileWaitingForTheGate_ThrowsNotAnsweringAndLeavesTheGateUsable()
    {
        using var deadline = new CancellationTokenSource();
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, handler, _) = Create(async (n, _) =>
        {
            if (n == 1)
            {
                await release.Task;
            }

            return await Ok();
        });

        var first = transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);
        var queued = transport.GetAsync(Url, CancellationToken.None, deadline.Token);
        deadline.Cancel();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => queued);
        Assert.IsType<TimeoutException>(ex.InnerException);
        release.SetResult(true);
        await first;
        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);
        Assert.Equal(2, handler.Requests.Count);
    }

    /// <summary>One request as the handler saw it.</summary>
    private sealed class Seen(Uri uri, string? cookie, bool connectionClose, string? accept)
    {
        public Uri Uri { get; } = uri;

        public string? Cookie { get; } = cookie;

        public bool ConnectionClose { get; } = connectionClose;

        public string? Accept { get; } = accept;
    }

    /// <summary>Answers from an async function (which may hang until cancelled); records headers and the peak number of requests in flight.</summary>
    private sealed class AsyncHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        private int _active;
        private int _maxConcurrency;

        public List<Seen> Requests { get; } = new();

        public int MaxConcurrency => Volatile.Read(ref _maxConcurrency);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int number;
            lock (Requests)
            {
                Requests.Add(new Seen(
                    request.RequestUri!,
                    request.Headers.TryGetValues("Cookie", out var cookies) ? string.Join("; ", cookies) : null,
                    request.Headers.ConnectionClose == true,
                    request.Headers.TryGetValues("Accept", out var accept) ? string.Join(", ", accept) : null));
                number = Requests.Count;
            }

            var active = Interlocked.Increment(ref _active);
            lock (Requests)
            {
                _maxConcurrency = Math.Max(_maxConcurrency, active);
            }

            try
            {
                return await respond(number, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }
    }
}
