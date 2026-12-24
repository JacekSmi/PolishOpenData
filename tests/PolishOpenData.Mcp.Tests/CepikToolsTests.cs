using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ModelContextProtocol.Protocol;
using PolishOpenData.Cepik;
using PolishOpenData.Tests.Shared;

namespace PolishOpenData.Mcp.Tests;

/// <summary>The CEPiK tools through a real MCP session; CEPiK answers from stubs and recorded fixtures.</summary>
public sealed class CepikToolsTests : IAsyncDisposable
{
    private const string CountTool = "count_vehicle_registrations";
    private const string DictionaryTool = "list_vehicle_dictionary";
    private const string Attribution = "Source: Ministerstwo Cyfryzacji, Centralna Ewidencja Pojazdów i Kierowców (api.cepik.gov.pl)";
    private const string Caveat = "Counts vehicles registered today (unless onlyRegistered is false) in the voivodeship where they are registered now, by the date of their first registration in Poland (or the last one, with dateType last).";

    private McpTestSession? _session;

    public async ValueTask DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }
    }

    // fastRetries: the production client waits seconds between asks and retries, so those tests register one with tiny
    // delays (or with the given options).
    private async Task<CallToolResult> CallAsync(StubHttpMessageHandler handler, string tool, Dictionary<string, object?> args, bool fastRetries = false, CepikClientOptions? options = null, TimeProvider? clock = null)
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        _session = await McpTestSession.StartAsync(
            http =>
            {
                http.ConfigurePrimaryHttpMessageHandler(() => handler);
                if ((fastRetries || options is not null) && http.Name.Contains("Cepik", StringComparison.Ordinal))
                {
                    var client = new CepikClient(new HttpClient(handler), options ?? new CepikClientOptions { RetryDelay = TimeSpan.Zero, CountRetryDelay = TimeSpan.Zero });
                    http.Services.AddSingleton<ICepikClient>(client);
                }
            },
            clock,
            TestContext.Current.CancellationToken);
        return await _session.Client.CallToolAsync(tool, args, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static string Text(CallToolResult result) => ((TextContentBlock)result.Content[0]).Text;

    private static JsonElement Data(CallToolResult result)
    {
        Assert.True(result.IsError != true, Text(result));
        return result.StructuredContent!.Value;
    }

    private static HttpResponseMessage Count(int count) =>
        StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"meta\":{\"count\":" + count + "},\"data\":[]}");

    private static StubHttpMessageHandler Counting(int count) => new(_ => Count(count));

    private static Dictionary<string, object?> Query(string voivodeship = "14", string from = "2024-01-01", string to = "2024-12-31") =>
        new() { ["voivodeship"] = voivodeship, ["from"] = from, ["to"] = to };

    [Fact]
    public async Task Count_OneVoivodeship_ReturnsCountCaveatAndSource()
    {
        var handler = Counting(123);

        var data = Data(await CallAsync(handler, CountTool, Query()));

        var row = Assert.Single(data.GetProperty("counts").EnumerateArray().ToList());
        Assert.Equal("14", row.GetProperty("code").GetString());
        Assert.Equal("mazowieckie", row.GetProperty("name").GetString());
        Assert.Equal(123, row.GetProperty("count").GetInt64());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("total").ValueKind);
        Assert.Equal(JsonValueKind.Null, data.GetProperty("hint").ValueKind);
        var query = data.GetProperty("query");
        Assert.Equal("mazowieckie", query.GetProperty("voivodeship").GetString());
        Assert.Equal("2024-01-01", query.GetProperty("from").GetString());
        Assert.Equal("2024-12-31", query.GetProperty("to").GetString());
        Assert.Equal("first", query.GetProperty("dateType").GetString());
        Assert.True(query.GetProperty("onlyRegistered").GetBoolean());
        Assert.Equal(Caveat, data.GetProperty("caveat").GetString());
        Assert.Equal(Attribution, data.GetProperty("source").GetString());
        Assert.Single(handler.RequestUris);
    }

    [Fact]
    public async Task Count_ByName_AndByCode_AreTheSame()
    {
        var byCode = Counting(7);
        var byName = Counting(7);
        var args = Query(voivodeship: "Województwo Mazowieckie");
        args["dateType"] = "LAST";
        args["onlyRegistered"] = false;
        var codeArgs = Query();
        codeArgs["dateType"] = "last";
        codeArgs["onlyRegistered"] = false;

        var first = Data(await CallAsync(byCode, CountTool, codeArgs)).GetRawText();
        var second = Data(await CallAsync(byName, CountTool, args)).GetRawText();

        Assert.Equal(first, second);
        Assert.Equal(byCode.RequestUris.Single(), byName.RequestUris.Single());
        Assert.Contains("typ-daty=2", byName.RequestUris.Single().AbsoluteUri, StringComparison.Ordinal);
        Assert.Contains("tylko-zarejestrowane=false", byName.RequestUris.Single().AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Count_All_ReturnsSeventeenRowsAndTotal()
    {
        var handler = Counting(5);

        var data = Data(await CallAsync(handler, CountTool, Query(voivodeship: "All")));

        Assert.Equal(17, data.GetProperty("counts").GetArrayLength());
        Assert.Equal(85, data.GetProperty("total").GetInt64());
        Assert.Equal("all", data.GetProperty("query").GetProperty("voivodeship").GetString());
        Assert.Equal(17, handler.RequestUris.Count);
    }

    [Fact]
    public async Task CountAll_OneVoivodeshipFails_ReturnsErrorWithoutTotal()
    {
        var handler = new StubHttpMessageHandler(r => r.RequestUri!.Query.Contains("wojewodztwo=14&", StringComparison.Ordinal)
            ? StubHttpMessageHandler.FromFixture(HttpStatusCode.GatewayTimeout, "cepik/error-504.json")
            : Count(5));

        var result = await CallAsync(handler, CountTool, Query(voivodeship: "all"), fastRetries: true);

        Assert.True(result.IsError);
        Assert.Equal("CEPiK is not answering right now (its API is known to be unstable); try again in a minute. Or ask per voivodeship.", Text(result));
        Assert.Null(result.StructuredContent);
    }

    [Theory]
    [InlineData(CountTool)]
    [InlineData(DictionaryTool)]
    public async Task NotAnswering_SaysSo(string tool)
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.FromFixture(HttpStatusCode.GatewayTimeout, "cepik/error-504.json"));

        var result = await CallAsync(handler, tool, tool == CountTool ? Query() : new() { ["dictionary"] = "fuels" }, fastRetries: true);

        Assert.True(result.IsError);
        Assert.Equal("CEPiK is not answering right now (its API is known to be unstable); try again in a minute.", Text(result));
    }

    [Theory]
    [InlineData(CountTool)]
    [InlineData(DictionaryTool)]
    public async Task TooManyRequests_ExplainsTheSharedLimit(string tool)
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.FromFixture(HttpStatusCode.TooManyRequests, "cepik/error-429.json"));
        // 3 s: the first 429 must arrive before the deadline, also on a slow runner
        var options = new CepikClientOptions { RetryDelay = TimeSpan.FromMilliseconds(10), OperationTimeout = TimeSpan.FromSeconds(3) };

        // a 429 streak ends only at the operation deadline, however many attempts it took
        var result = await CallAsync(handler, tool, tool == CountTool ? Query() : new() { ["dictionary"] = "fuels" }, options: options);

        Assert.True(result.IsError);
        Assert.Equal("CEPiK limits parallel connections for all its users; try again in a minute.", Text(result));
    }

    [Fact]
    public async Task Count_WindowOverTwoYears_ReturnsSplitHint_NoRequest()
    {
        var handler = Counting(1);

        var result = await CallAsync(handler, CountTool, Query(from: "2020-01-01", to: "2022-01-02"));

        Assert.True(result.IsError);
        Assert.Contains("a window of at most 2 years: split it", Text(result), StringComparison.Ordinal);
        Assert.Empty(handler.RequestUris);
    }

    [Theory]
    [InlineData("14", "01.01.2024", null, "dates as YYYY-MM-DD")]
    [InlineData("14", null, null, "dates as YYYY-MM-DD")]
    [InlineData("14", "2024-01-01", "2024-13-01", "dates as YYYY-MM-DD")]
    [InlineData("14", "9999-12-31", null, "future")]
    [InlineData("14", "2024-02-01", "2024-01-01", "before from")]
    [InlineData(null, "2024-01-01", null, "voivodeship: a code like 14, a name like mazowieckie, or all")]
    [InlineData("Mazovia", "2024-01-01", null, "voivodeship: a code like 14, a name like mazowieckie, or all")]
    public async Task Count_BadInput_ReturnsError_NoRequest(string? voivodeship, string? from, string? to, string expected)
    {
        var handler = Counting(1);

        var result = await CallAsync(handler, CountTool, new() { ["voivodeship"] = voivodeship, ["from"] = from, ["to"] = to });

        Assert.True(result.IsError);
        Assert.Contains(expected, Text(result), StringComparison.Ordinal);
        Assert.Empty(handler.RequestUris);
    }

    [Theory]
    [InlineData("dateType", "newest", "dateType: first or last.")]
    [InlineData("make", "A\u0001", "Make must have 1 to 100 characters and no control characters.")]
    public async Task Count_BadOption_ReturnsError_NoRequest(string name, string value, string expected)
    {
        var handler = Counting(1);
        var args = Query();
        args[name] = value;

        var result = await CallAsync(handler, CountTool, args);

        Assert.True(result.IsError);
        Assert.Equal(expected, Text(result));
        Assert.Empty(handler.RequestUris);
    }

    // 23:30 UTC on 14 March is already 15 March in Warsaw: the tool and the library agree on that date.
    [Fact]
    public async Task Count_TodayIsTheWarsawDate()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 14, 23, 30, 0, TimeSpan.Zero));

        var data = Data(await CallAsync(Counting(5), CountTool, new() { ["voivodeship"] = "14", ["from"] = "2026-03-15" }, clock: clock));
        var future = await CallAsync(Counting(5), CountTool, new() { ["voivodeship"] = "14", ["from"] = "2026-03-16" }, clock: clock);

        Assert.Equal("2026-03-15", data.GetProperty("query").GetProperty("to").GetString());
        Assert.True(future.IsError);
        Assert.Equal("from must not be in the future.", Text(future));
    }

    [Fact]
    public async Task Count_ZeroWithFilter_AddsDictionaryHint()
    {
        var args = Query();
        args["fuel"] = "benzyna";

        var data = Data(await CallAsync(Counting(0), CountTool, args));

        Assert.Equal("No vehicles matched; check the exact value with list_vehicle_dictionary.", data.GetProperty("hint").GetString());
    }

    [Fact]
    public async Task Count_UppercasesFilters()
    {
        var handler = Counting(3);
        var args = Query();
        args["make"] = " toyota ";
        args["fuel"] = "";
        args["vehicleType"] = "samochód osobowy";

        var data = Data(await CallAsync(handler, CountTool, args));

        var uri = handler.RequestUris.Single().AbsoluteUri;
        Assert.Contains("filter%5Bmarka%5D=TOYOTA&", uri, StringComparison.Ordinal);
        Assert.DoesNotContain("rodzaj-paliwa", uri, StringComparison.Ordinal);
        Assert.Equal("TOYOTA", data.GetProperty("query").GetProperty("make").GetString());
        Assert.Equal("SAMOCHÓD OSOBOWY", data.GetProperty("query").GetProperty("vehicleType").GetString());
    }

    [Fact]
    public async Task Count_UnknownValue_PointsToDictionary()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.FromFixture(HttpStatusCode.BadRequest, "cepik/error-unknown-value-400.json"));
        var args = Query();
        args["vehicleType"] = "zzz-nie-istnieje";

        var result = await CallAsync(handler, CountTool, args);

        Assert.True(result.IsError);
        Assert.Equal(
            "CEPiK does not know this value; check the exact spelling with list_vehicle_dictionary. CEPiK rejected the request: Parametr rodzaj-pojazdu ma nieprawidłową wartość ZZZ-NIE-ISTNIEJE",
            Text(result));
    }

    [Fact]
    public async Task Count_CountNotReady_ReturnsAskAgainMessage()
    {
        // limit + 1 on every ask is CEPiK's placeholder
        var handler = new StubHttpMessageHandler(r => Count(int.Parse(
            r.RequestUri!.Query.Split("limit=")[1].Split('&')[0], System.Globalization.CultureInfo.InvariantCulture) + 1));

        var result = await CallAsync(handler, CountTool, Query(), fastRetries: true);

        Assert.True(result.IsError);
        Assert.Equal("CEPiK is still counting this query; ask the same question again in a moment.", Text(result));
    }

    private static StubHttpMessageHandler Dictionary(params string[] keys) => new(_ => StubHttpMessageHandler.Json(
        HttpStatusCode.OK,
        "{\"data\":{\"attributes\":{\"dostepne-rekordy-slownika\":[" +
        string.Join(",", keys.Select(k => "{\"klucz-slownika\":\"" + k + "\",\"wartosc-slownika\":null}")) + "]}}}"));

    [Fact]
    public async Task Dictionary_ContainsFilter_IsDiacriticInsensitive()
    {
        var handler = new StubHttpMessageHandler(_ => StubHttpMessageHandler.FromFixture(HttpStatusCode.OK, "cepik/dictionary-voivodeships.json"));

        var data = Data(await CallAsync(handler, DictionaryTool, new() { ["dictionary"] = "voivodeships", ["contains"] = "slaskie" }));

        var entries = data.GetProperty("entries").EnumerateArray().ToList();
        Assert.Equal(2, data.GetProperty("totalMatches").GetInt32());   // ŚLĄSKIE and DOLNOŚLĄSKIE
        Assert.Contains(entries, e => e.GetProperty("value").GetString() == "ŚLĄSKIE");
        Assert.Equal("voivodeships", data.GetProperty("dictionary").GetString());
        Assert.Equal(Attribution, data.GetProperty("source").GetString());
    }

    [Fact]
    public async Task Dictionary_CapsAtFiftyAndReportsTotal()
    {
        var handler = Dictionary([.. Enumerable.Range(1, 60).Select(i => "MARKA " + i)]);

        var data = Data(await CallAsync(handler, DictionaryTool, new() { ["dictionary"] = "makes" }));

        Assert.Equal(60, data.GetProperty("totalMatches").GetInt32());
        Assert.Equal(50, data.GetProperty("entries").GetArrayLength());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("colours")]
    public async Task Dictionary_UnknownName_ReturnsError_NoRequest(string? dictionary)
    {
        var handler = Dictionary("A");

        var result = await CallAsync(handler, DictionaryTool, new() { ["dictionary"] = dictionary });

        Assert.True(result.IsError);
        Assert.Contains("production-methods", Text(result), StringComparison.Ordinal);
        Assert.Empty(handler.RequestUris);
    }
}
