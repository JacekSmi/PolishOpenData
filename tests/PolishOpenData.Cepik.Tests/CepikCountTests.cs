using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using PolishOpenData.Internal;
using PolishOpenData.Tests.Shared;

namespace PolishOpenData.Cepik.Tests;

public class CepikCountTests
{
    private static readonly DateOnly Today = WarsawTime.Today(TimeProvider.System);
    private static readonly CepikVehicleQuery Query = new(CepikVoivodeship.Opolskie, Today.AddDays(-30));
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static CepikClientOptions Fast() => new() { CountRetryDelay = TimeSpan.Zero };

    private static HttpResponseMessage CountResponse(long count) => StubHttpMessageHandler.Json(
        HttpStatusCode.OK, "{\"data\":[],\"meta\":{\"count\":" + count + "}}");

    // Answers the n-th request with the n-th count.
    private static (CepikClient Client, StubHttpMessageHandler Handler) Sequence(CepikClientOptions options, params long[] counts)
    {
        var next = 0;
        var handler = new StubHttpMessageHandler(_ => CountResponse(counts[next++]));
        return (new CepikClient(new HttpClient(handler), options), handler);
    }

    private static string Param(Uri uri, string name) =>
        uri.Query.TrimStart('?').Split('&').Single(p => p.StartsWith(name + "=", StringComparison.Ordinal)).Substring(name.Length + 1);

    private static string Code(HttpRequestMessage request) => Param(request.RequestUri!, "wojewodztwo");

    [Theory]
    [InlineData(new long[] { 1161 }, 1161)]
    [InlineData(new long[] { 2, 2 }, 2)]
    [InlineData(new long[] { 2, 390815 }, 390815)]
    [InlineData(new long[] { 2, 3, 35192 }, 35192)]
    [InlineData(new long[] { 2, 3, 3 }, 3)]
    [InlineData(new long[] { 2, 3, 4, 799767 }, 799767)] // seen live in Mazowieckie
    public async Task Count_AsksUntilTheCountIsNotThePlaceholder(long[] answers, long expected)
    {
        var (client, handler) = Sequence(Fast(), answers);

        var result = await client.CountVehiclesAsync(Query, Token);

        Assert.Equal(new CepikVehicleCount(CepikVoivodeship.Opolskie, Query.From, Today, expected), result);
        Assert.Equal(
            Enumerable.Range(1, answers.Length).Select(k => k.ToString(CultureInfo.InvariantCulture)),
            handler.Requests.Select(r => Param(r.Uri, "limit")));
    }

    [Fact]
    public async Task Today_IsTheWarsawDate()
    {
        // 23:30 UTC on 14 March is already 15 March in Warsaw (UTC+1)
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 14, 23, 30, 0, TimeSpan.Zero));
        var handler = new StubHttpMessageHandler(_ => CountResponse(5));
        var client = new CepikClient(new HttpClient(handler), Fast(), clock);
        var march15 = new DateOnly(2026, 3, 15);

        var count = await client.CountVehiclesAsync(new CepikVehicleQuery(CepikVoivodeship.Opolskie, march15), Token);

        Assert.Equal(march15, count.To);
        var future = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => client.CountVehiclesAsync(new CepikVehicleQuery(CepikVoivodeship.Opolskie, march15.AddDays(1)), Token));
        Assert.Equal("From", future.ParamName);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Count_PlaceholderEveryAsk_ThrowsCountNotReady()
    {
        var options = Fast();
        options.MaxCountAsks = 3;
        var (client, handler) = Sequence(options, 2, 3, 4);

        var exception = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => client.CountVehiclesAsync(Query, Token));

        Assert.Equal("count-not-ready", exception.ErrorCode);
        Assert.True(exception.IsTransient);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"data\":[]}")]
    [InlineData("{\"meta\":{\"count\":5}}")]
    [InlineData("{\"data\":[],\"meta\":{\"count\":-1}}")]
    public async Task Count_BodyWithoutDataOrCount_ThrowsUnreadable(string body)
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(HttpStatusCode.OK, body));
        var client = new CepikClient(new HttpClient(handler), Fast());

        var exception = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => client.CountVehiclesAsync(Query, Token));

        Assert.Equal(HttpStatusCode.OK, exception.StatusCode);
        Assert.Equal(body, exception.ResponseSnippet);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"data\":{}}")]
    [InlineData("{\"data\":{\"attributes\":{}}}")]
    public async Task Dictionary_BodyWithoutEntries_ThrowsUnreadable(string body)
    {
        var (client, _) = Create(_ => StubHttpMessageHandler.Json(HttpStatusCode.OK, body));

        await Assert.ThrowsAsync<PolishOpenDataApiException>(() => client.GetDictionaryAsync(CepikDictionary.Fuels, Token));
    }

    [Fact]
    public async Task UndefinedDateType_Throws()
    {
        var (client, handler) = Create(_ => CountResponse(5));
        var query = Query with { DateType = (CepikDateType)3 };

        foreach (var call in new Func<Task>[]
        {
            () => client.CountVehiclesAsync(query, Token),
            () => client.CountVehiclesInAllVoivodeshipsAsync(query, Token),
            () => client.GetVehiclesAsync(query, cancellationToken: Token),
        })
        {
            Assert.Equal("DateType", (await Assert.ThrowsAsync<ArgumentOutOfRangeException>(call)).ParamName);
        }

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Count_UndefinedVoivodeship_Throws()
    {
        var (client, handler) = Create(_ => CountResponse(5));

        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => client.CountVehiclesAsync(Query with { Voivodeship = (CepikVoivodeship)3 }, Token));

        Assert.Equal("Voivodeship", exception.ParamName);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task National_AsksAll17InOrder_AndSums()
    {
        var next = 0;
        var (client, handler) = Create(_ => CountResponse(100 + next++));

        // Voivodeship is ignored, so even an undefined value is accepted
        var result = await client.CountVehiclesInAllVoivodeshipsAsync(Query with { Voivodeship = (CepikVoivodeship)3 }, Token);

        Assert.Equal(CepikVoivodeships.All, result.ByVoivodeship.Select(c => c.Voivodeship));
        Assert.Equal(Enumerable.Range(100, 17).Select(n => (long)n), result.ByVoivodeship.Select(c => c.Count));
        Assert.Equal(result.ByVoivodeship.Sum(c => c.Count), result.Total);
        Assert.Equal((Query.From, Today), (result.From, result.To));
        Assert.Equal(CepikVoivodeships.All.Select(v => v.ToCode()), handler.Requests.Select(r => Param(r.Uri, "wojewodztwo")));
    }

    [Fact]
    public async Task National_SecondPassOnlyForPlaceholders()
    {
        var late = new[] { "02", "14", "XX" };
        var (client, handler) = Create(request =>
            CountResponse(late.Contains(Code(request)) ? (Param(request.RequestUri!, "limit") == "1" ? 2 : 50) : 10));

        var result = await client.CountVehiclesInAllVoivodeshipsAsync(Query, Token);

        Assert.Equal(CepikVoivodeships.All, result.ByVoivodeship.Select(c => c.Voivodeship));
        Assert.Equal(CepikVoivodeships.All.Select(v => late.Contains(v.ToCode()) ? 50L : 10L), result.ByVoivodeship.Select(c => c.Count));
        Assert.Equal(20, handler.Requests.Count);
        Assert.Equal(late, handler.Requests.Skip(17).Select(r => Param(r.Uri, "wojewodztwo")));
    }

    [Fact]
    public async Task National_StillPending_ThrowsCountNotReady()
    {
        var options = Fast();
        options.MaxCountAsks = 2;
        var (client, handler) = Create(
            request => CountResponse(Code(request) == "14" ? int.Parse(Param(request.RequestUri!, "limit"), CultureInfo.InvariantCulture) + 1 : 10), options);

        var exception = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => client.CountVehiclesInAllVoivodeshipsAsync(Query, Token));

        Assert.Equal("count-not-ready", exception.ErrorCode);
        Assert.Equal(18, handler.Requests.Count);
    }

    [Fact]
    public async Task National_OneFails_Throws()
    {
        var (client, _) = Create(request => Code(request) == "24"
            ? StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, "{\"errors\":[{\"error-reason\":\"no\"}]}")
            : CountResponse(10));

        await Assert.ThrowsAsync<PolishOpenDataApiException>(() => client.CountVehiclesInAllVoivodeshipsAsync(Query, Token));
    }

    [Fact]
    public async Task National_UsesNationalDeadline()
    {
        var handler = new CepikTransportTests.AsyncHandler(async (number, token) =>
        {
            if (number == 1)
            {
                await Task.Delay(Short + Short + Short, token);
            }

            return CountResponse(10);
        });
        var options = new CepikClientOptions { OperationTimeout = Short, NationalOperationTimeout = Long };

        var result = await new CepikClient(new HttpClient(handler), options).CountVehiclesInAllVoivodeshipsAsync(Query, Token);

        Assert.Equal(170, result.Total);
    }

    [Theory]
    [InlineData("count")]
    [InlineData("national")]
    [InlineData("vehicles")]
    [InlineData("dictionary")]
    public async Task Deadline_HangingRequest_ThrowsHttpRequestException(string method)
    {
        var handler = new CepikTransportTests.AsyncHandler(async (_, token) =>
        {
            await Task.Delay(Long, token);
            return CountResponse(10);
        });
        var options = new CepikClientOptions { OperationTimeout = Short, NationalOperationTimeout = Short };
        var client = new CepikClient(new HttpClient(handler), options);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => Call(client, method, Token));

        Assert.IsType<TimeoutException>(exception.InnerException);
    }

    [Theory]
    [InlineData("count")]
    [InlineData("national")]
    [InlineData("vehicles")]
    [InlineData("dictionary")]
    public async Task CallerCancel_HangingRequest_ThrowsOperationCanceled(string method)
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var handler = new CepikTransportTests.AsyncHandler(async (_, token) =>
        {
            caller.Cancel();
            await Task.Delay(Long, token);
            return CountResponse(10);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Call(new CepikClient(new HttpClient(handler)), method, caller.Token));
    }

    [Theory]
    [InlineData("count")]
    [InlineData("national")]
    public async Task Deadline_DuringCountDelay_ThrowsHttpRequestException(string method)
    {
        var options = new CepikClientOptions { CountRetryDelay = Long, OperationTimeout = TimeSpan.FromMilliseconds(500), NationalOperationTimeout = TimeSpan.FromMilliseconds(500) };
        var (client, _) = Create(request => CountResponse(int.Parse(Param(request.RequestUri!, "limit"), CultureInfo.InvariantCulture) + 1), options);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => Call(client, method, Token));

        Assert.IsType<TimeoutException>(exception.InnerException);
    }

    [Theory]
    [InlineData("count", 2)]
    [InlineData("national", 17)]
    public async Task CallerCancel_DuringCountDelay_ThrowsOperationCanceled(string method, int requestsBeforeDelay)
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var sent = 0;
        var (client, handler) = Create(
            request =>
            {
                if (++sent == requestsBeforeDelay)
                {
                    caller.CancelAfter(Short);
                }

                return CountResponse(int.Parse(Param(request.RequestUri!, "limit"), CultureInfo.InvariantCulture) + 1);
            },
            new CepikClientOptions { CountRetryDelay = Long });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Call(client, method, caller.Token));

        Assert.Equal(requestsBeforeDelay, handler.Requests.Count);
    }

    private static (CepikClient Client, StubHttpMessageHandler Handler) Create(
        Func<HttpRequestMessage, HttpResponseMessage> respond, CepikClientOptions? options = null)
    {
        var handler = new StubHttpMessageHandler(respond);
        return (new CepikClient(new HttpClient(handler), options ?? Fast()), handler);
    }

    private static Task Call(CepikClient client, string method, CancellationToken token) => method switch
    {
        "count" => client.CountVehiclesAsync(Query, token),
        "national" => client.CountVehiclesInAllVoivodeshipsAsync(Query, token),
        "vehicles" => client.GetVehiclesAsync(Query, cancellationToken: token),
        _ => client.GetDictionaryAsync(CepikDictionary.Fuels, token),
    };
}
