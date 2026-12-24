using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        Func<int, CancellationToken, Task<HttpResponseMessage>> respond, TimeSpan? attemptTimeout = null, string? cookie = null, Action<CepikClientOptions>? configure = null)
    {
        var handler = new AsyncHandler(respond);
        var state = new CepikClientState { NodeCookie = cookie };
        var options = Options(attemptTimeout);
        configure?.Invoke(options);
        return (new CepikTransport(new HttpClient(handler), options, state), handler, state);
    }

    private static Task<HttpResponseMessage> Stalled(int status, StallingStream body) =>
        Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StreamContent(body) });

    // Fails instead of hanging the run when a stalled body is never cut.
    private static async Task<T> Within<T>(Task<T> call)
    {
        Assert.Same(call, await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(10))));
        return await call;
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
        // 1 s, not 200 ms: the second attempt must answer in time even on a cold net472 run
        var (transport, handler, _) = Create((n, ct) => n == 1 ? Hang(ct) : Ok(), TimeSpan.FromSeconds(1), NodeCookie);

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

    // 429s do not use up MaxAttempts (3 here): only the operation deadline ends a streak.
    [Fact]
    public async Task TooManyRequests_Always_ThrowsQuotaExceededAtTheDeadline()
    {
        using var deadline = new CancellationTokenSource();
        var (transport, handler, _) = Create((n, _) =>
        {
            if (n == 5)
            {
                deadline.Cancel();
            }

            return Status(429, "cepik/error-429.json");
        });

        var ex = await Assert.ThrowsAsync<QuotaExceededException>(() => transport.GetAsync(Url, CancellationToken.None, deadline.Token));

        Assert.Equal(5, handler.Requests.Count);
        Assert.Equal((HttpStatusCode)429, ex.StatusCode);
        Assert.Contains("parallel connections", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TooManyRequests_LongStreakThenSuccess_Succeeds()
    {
        var (transport, handler, _) = Create((n, _) => n <= 6 ? Status(429, "cepik/error-429.json") : Ok(), configure: o => o.MaxAttempts = 4);

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal(7, handler.Requests.Count);
    }

    [Fact]
    public async Task TooManyRequests_ThenHang_DeadlineExpires_ThrowsQuotaExceeded()
    {
        using var deadline = new CancellationTokenSource();
        var secondArrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, handler, _) = Create((n, ct) =>
        {
            if (n == 1)
            {
                return Status(429, "cepik/error-429.json");
            }

            secondArrived.TrySetResult(true);
            return Hang(ct);
        });

        var call = transport.GetAsync(Url, CancellationToken.None, deadline.Token);
        await secondArrived.Task;
        deadline.Cancel();

        await Assert.ThrowsAsync<QuotaExceededException>(() => call);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task TooManyRequests_Then504_DeadlineExpires_ThrowsNotAnswering()
    {
        using var deadline = new CancellationTokenSource();
        var thirdArrived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, handler, _) = Create((n, ct) =>
        {
            switch (n)
            {
                case 1:
                    return Status(429, "cepik/error-429.json");
                case 2:
                    return Status(504, "cepik/error-504.json");
                default:
                    thirdArrived.TrySetResult(true);
                    return Hang(ct);
            }
        });

        var call = transport.GetAsync(Url, CancellationToken.None, deadline.Token);
        await thirdArrived.Task;
        deadline.Cancel();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => call);
        Assert.Contains("CEPiK is not answering", ex.Message, StringComparison.Ordinal);
        Assert.IsType<TimeoutException>(ex.InnerException);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task TooManyRequests_CallerCancelsDuringTheWait_ThrowsOperationCanceled()
    {
        using var caller = new CancellationTokenSource();
        using var deadline = new CancellationTokenSource();
        var answered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (transport, handler, _) = Create(
            (_, _) =>
            {
                answered.TrySetResult(true);
                return Status(429, "cepik/error-429.json");
            },
            configure: o => o.RetryDelay = TimeSpan.FromSeconds(30));

        var call = transport.GetAsync(Url, caller.Token, deadline.Token);
        await answered.Task;
        caller.Cancel();
        deadline.Cancel();   // both fire: the caller still wins

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task TooManyRequests_NonQuotaFailures_StillUseMaxAttempts()
    {
        // 429s in between do not reset or consume the three attempts of the 504s
        var (transport, handler, _) = Create((n, _) => n % 2 == 1 ? Status(429, "cepik/error-429.json") : Status(504, "cepik/error-504.json"));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Contains("CEPiK is not answering", ex.Message, StringComparison.Ordinal);
        Assert.Equal(6, handler.Requests.Count);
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
#if NET
        Assert.Equal(HttpStatusCode.GatewayTimeout, Assert.IsType<HttpRequestException>(ex.InnerException).StatusCode);
#endif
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
    public async Task BaseAddressWithoutTrailingSlash_KeepsItsLastSegment()
    {
        var (transport, handler, _) = Create((_, _) => Ok(), configure: o => o.BaseAddress = new Uri("https://example.test/api"));

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        Assert.Equal(new Uri("https://example.test/api/pojazdy?wojewodztwo=16"), handler.Requests[0].Uri);
    }

    [Fact]
    public async Task TooManyRequests_DoublesTheDelay()
    {
        var (transport, handler, _) = Create(
            (n, _) => n <= 3 ? Status(429, "cepik/error-429.json") : Ok(),
            configure: o =>
            {
                o.RetryDelay = TimeSpan.FromMilliseconds(50);
                o.MaxAttempts = 1;
            });
        var clock = Stopwatch.StartNew();

        await transport.GetAsync(Url, CancellationToken.None, CancellationToken.None);

        // 50 + 100 + 200 = 350 ms with doubling, 150 ms without; the bound leaves room for timer granularity
        Assert.True(clock.ElapsedMilliseconds >= 300, clock.ElapsedMilliseconds + " ms");
        Assert.Equal(4, handler.Requests.Count);
    }

    [Fact]
    public void QuotaDelay_DoublesPerConsecutive429_CappedAt8Seconds()
    {
        var second = TimeSpan.FromSeconds(1);
        Assert.Equal(second, CepikTransport.QuotaDelay(null, second));
        Assert.Equal(TimeSpan.FromSeconds(2), CepikTransport.QuotaDelay(second, second));
        Assert.Equal(TimeSpan.FromSeconds(8), CepikTransport.QuotaDelay(TimeSpan.FromSeconds(4), second));
        Assert.Equal(TimeSpan.FromSeconds(8), CepikTransport.QuotaDelay(TimeSpan.FromSeconds(8), second));
        Assert.Equal(TimeSpan.FromSeconds(8), CepikTransport.QuotaDelay(null, TimeSpan.FromMinutes(1)));
        Assert.Equal(TimeSpan.Zero, CepikTransport.QuotaDelay(TimeSpan.Zero, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(200)]   // ReadBytesAsync
    [InlineData(400)]   // ReadJsonAsync
    [InlineData(401)]   // ThrowForStatusAsync
    public async Task BodyStall_IsCutByTheAttemptTimeout(int status)
    {
        var (transport, handler, state) = Create((_, _) => Stalled(status, new StallingStream()), Short, NodeCookie);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => Within(transport.GetAsync(Url, CancellationToken.None, CancellationToken.None)));

        Assert.Contains("CEPiK is not answering", ex.Message, StringComparison.Ordinal);
        Assert.IsType<TimeoutException>(ex.InnerException);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Null(state.NodeCookie);
    }

    [Fact]
    public async Task BodyStall_CallerCancellation_ThrowsOperationCanceled()
    {
        using var caller = new CancellationTokenSource();
        var body = new StallingStream();
        var (transport, handler, _) = Create((_, _) => Stalled(200, body));

        var call = transport.GetAsync(Url, caller.Token, CancellationToken.None);
        await body.Stalled.Task;
        caller.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Within(call));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task BodyStall_DeadlineExpires_ThrowsNotAnsweringWithTimeoutInside()
    {
        using var deadline = new CancellationTokenSource();
        var body = new StallingStream();
        var (transport, handler, _) = Create((_, _) => Stalled(200, body));

        var call = transport.GetAsync(Url, CancellationToken.None, deadline.Token);
        await body.Stalled.Task;
        deadline.Cancel();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => Within(call));
        Assert.IsType<TimeoutException>(ex.InnerException);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task TooManyRequests_ThenBodyStall_DeadlineExpires_ThrowsNotAnswering()
    {
        using var deadline = new CancellationTokenSource();
        var body = new StallingStream();
        var (transport, handler, _) = Create((n, _) => n == 1 ? Status(429, "cepik/error-429.json") : Stalled(200, body));

        var call = transport.GetAsync(Url, CancellationToken.None, deadline.Token);
        await body.Stalled.Task;
        deadline.Cancel();

        // the last answer was a 200 whose body stalled, not the 429 before it
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => Within(call));
        Assert.IsType<TimeoutException>(ex.InnerException);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Theory]
    [InlineData("text/html", "<html><body>Request Rejected</body></html>")]
    [InlineData("application/json", "  <html>blocked</html>")]
    public async Task HtmlBlockPageOn200_ThrowsBlocked(string mediaType, string html)
    {
        var (transport, handler, _) = Create((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8, mediaType) }));

        var ex = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => transport.GetAsync(Url, CancellationToken.None, CancellationToken.None));

        Assert.Equal("blocked", ex.ErrorCode);
        Assert.True(ex.IsTransient);
        Assert.Single(handler.Requests);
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

    /// <summary>
    /// A body that sends one byte and then stalls, ignoring the cancellation token (like a socket read on .NET Framework);
    /// only <see cref="Stream.Dispose()"/> ends the read, with an <see cref="IOException"/>.
    /// </summary>
#pragma warning disable CA1844 // the base memory-based ReadAsync forwards to the array-based one, which is all a test needs
    private sealed class StallingStream : Stream
#pragma warning restore CA1844
    {
        private readonly TaskCompletionSource<bool> _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _sentFirstByte;

        public TaskCompletionSource<bool> Stalled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (!_sentFirstByte)
            {
                _sentFirstByte = true;
                buffer[offset] = (byte)'{';
                return 1;
            }

            Stalled.TrySetResult(true);
            await _disposed.Task;   // the token is ignored on purpose
            throw new IOException("The connection was aborted.");
        }

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _disposed.TrySetResult(true);
            base.Dispose(disposing);
        }
    }

    /// <summary>One request as the handler saw it.</summary>
    internal sealed class Seen(Uri uri, string? cookie, bool connectionClose, string? accept)
    {
        public Uri Uri { get; } = uri;

        public string? Cookie { get; } = cookie;

        public bool ConnectionClose { get; } = connectionClose;

        public string? Accept { get; } = accept;
    }

    /// <summary>Answers from an async function (which may hang until cancelled); records headers and the peak number of requests in flight.</summary>
    internal sealed class AsyncHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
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
