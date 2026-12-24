using System;
using System.Collections.Generic;
using System.Linq;
using ModelContextProtocol.Client;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ModelContextProtocol.Protocol;
using PolishOpenData.Tests.Shared;

namespace PolishOpenData.Mcp.Tests;

/// <summary>
/// Runs the production DI wiring (<c>AddPolishOpenDataServices</c> + <c>AddMcpServer</c> + <c>AddPolishOpenDataTools</c>)
/// behind a real MCP session, connected over an in-memory pipe transport. Every other test in this project calls tool
/// methods directly, which never exercises <c>AddCallToolFilter</c> — a Dependabot SDK bump could silently change how
/// (or whether) it reports tool errors without any of those tests noticing.
/// </summary>
public sealed class McpServerEndToEndTests
{
    [Fact]
    public async Task Protocol_error_text_is_the_tool_error_not_the_generic_sdk_message()
    {
        var stub = new StubHttpMessageHandler(request =>
            request.RequestUri!.AbsolutePath == "/api/search/nip/7740001454"
                ? StubHttpMessageHandler.FromFixture((HttpStatusCode)429, "bialalista/synthetic-error-429-wl191-limit.json")
                : StubHttpMessageHandler.Empty(HttpStatusCode.NotFound));

        await using var session = await StartAsync(stub);
        var result = await session.Client.CallToolAsync(
            "lookup_company",
            new Dictionary<string, object?> { ["nip"] = "7740001454" },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsError == true);
        var text = ((TextContentBlock)result.Content[0]).Text;
        Assert.StartsWith("Request limit reached:", text, StringComparison.Ordinal);
        Assert.DoesNotContain("An error occurred invoking", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_upstream_call_is_not_cached()
    {
        // A KRS call: Biała Lista's quota guard is untouched by the 429 test above (a fresh session per test), but
        // using KRS here keeps this test's own upstream failure independent of the quota guard entirely.
        var stub = new StubHttpMessageHandler(_ => StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, "{}"));
        await using var session = await StartAsync(stub);
        var arguments = new Dictionary<string, object?> { ["krs"] = "555001" };

        var first = await session.Client.CallToolAsync("get_krs_extract", arguments, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.IsError == true);
        Assert.Single(stub.RequestUris);

        var second = await session.Client.CallToolAsync("get_krs_extract", arguments, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(second.IsError == true);
        Assert.Equal(2, stub.RequestUris.Count);   // asked the stub again: the failed first call was not cached
    }

    [Fact]
    public async Task Server_lists_all_tools_and_keeps_the_progress_parameter_out_of_the_offline_tool_schema()
    {
        await using var session = await StartAsync(new StubHttpMessageHandler(_ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound)));
        var tools = await session.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            ["check_vat_bank_account", "check_vat_bank_account_offline", "count_vehicle_registrations", "find_parcel", "find_statistical_unit", "geocode_address", "get_krs_extract", "get_legal_act", "get_legal_article", "get_sejm_body", "get_sejm_process", "get_sejm_voting", "get_statistics", "list_vehicle_dictionary", "lookup_company", "property_prices", "search_legal_acts", "search_sejm_processes", "search_sejm_votings", "search_statistics", "validate_identifier"],
            tools.Select(t => t.Name).Order(StringComparer.Ordinal).ToArray());
        var offline = tools.Single(t => t.Name == "check_vat_bank_account_offline");
        Assert.Contains("about 250 MB", offline.Description, StringComparison.Ordinal);
        var properties = offline.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["date", "pairs"], properties);
        Assert.Equal(true, offline.ProtocolTool.Annotations?.ReadOnlyHint);
    }

    [Fact]
    public async Task Without_a_key_the_tool_list_is_unchanged()
    {
        await using var session = await StartAsync(new StubHttpMessageHandler(_ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound)));
        var tools = await session.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain(tools, t => t.Name == "lookup_regon");
        Assert.Equal(21, tools.Count);
        Assert.DoesNotContain("lookup_regon", session.Client.ServerInstructions ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("property_prices", session.Client.ServerInstructions ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("RCN", session.Client.ServerInstructions ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("dummy-key-not-a-secret", true)]
    [InlineData(" \n", false)]
    [InlineData("", false)]
    public async Task Lookup_regon_is_listed_only_for_a_non_blank_key(string key, bool listed)
    {
        await using var session = await McpTestSession.StartAsync(
            http => http.ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(_ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound))),
            new FakeTimeProvider(new DateTimeOffset(2026, 10, 15, 8, 0, 0, TimeSpan.Zero)),
            TestContext.Current.CancellationToken,
            regonKey: key);
        var tools = await session.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(listed, tools.Any(t => t.Name == "lookup_regon"));
        Assert.Equal(listed ? 22 : 21, tools.Count);
        Assert.Equal(listed, (session.Client.ServerInstructions ?? string.Empty).Contains("lookup_regon", StringComparison.Ordinal));
        if (listed)
        {
            var instructions = session.Client.ServerInstructions!;
            Assert.Contains("status and dates, main PKD activity", instructions, StringComparison.Ordinal);   // what the model needs to pick the tool
            Assert.Contains("REGON: GUS", instructions, StringComparison.Ordinal);                           // and to cite the source
            var tool = tools.Single(t => t.Name == "lookup_regon");
            Assert.Equal(["krs", "nip", "regon"], tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        }
    }

    [Fact]
    public void Function_factory_has_the_fix_for_injected_parameters_leaking_into_tool_schemas()
    {
        // dotnet/extensions#7675: before 10.9.0, concurrent tool creation could put `progress` into the offline tool's schema.
        var informational = typeof(Microsoft.Extensions.AI.AIFunctionFactory).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .Cast<System.Reflection.AssemblyInformationalVersionAttribute>().Single().InformationalVersion;
        Assert.True(Version.Parse(informational.Split('+', '-')[0]) >= new Version(10, 9, 0), informational);
    }

    private static Task<McpTestSession> StartAsync(HttpMessageHandler handler) =>
        McpTestSession.StartAsync(
            http => http.ConfigurePrimaryHttpMessageHandler(() => handler),
            new FakeTimeProvider(new DateTimeOffset(2026, 9, 24, 8, 0, 0, TimeSpan.Zero)),
            TestContext.Current.CancellationToken);
}
