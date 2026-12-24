using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PolishOpenData.Mcp;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(IdentifierValidationReport))]
[JsonSerializable(typeof(CompanyOverview))]
[JsonSerializable(typeof(VatAccountCheck))]
[JsonSerializable(typeof(KrsExtractView))]
[JsonSerializable(typeof(VatAccountOfflineCheck))]
[JsonSerializable(typeof(OfflineVatPair[]))]
[JsonSerializable(typeof(GeocodeResult))]
[JsonSerializable(typeof(FindParcelResult))]
[JsonSerializable(typeof(RegonOverview))]
[JsonSerializable(typeof(CeidgOverview))]
[JsonSerializable(typeof(int[]))]
[JsonSerializable(typeof(BdlUnitSearchResult))]
[JsonSerializable(typeof(BdlVariableSearchResult))]
[JsonSerializable(typeof(BdlStatisticsResult))]
[JsonSerializable(typeof(EliSearchResult))]
[JsonSerializable(typeof(EliActDetails))]
[JsonSerializable(typeof(EliArticleResult))]
[JsonSerializable(typeof(SejmProcessSearchResult))]
[JsonSerializable(typeof(SejmProcessResult))]
[JsonSerializable(typeof(SejmVotingSearchResult))]
[JsonSerializable(typeof(SejmVotingResult))]
[JsonSerializable(typeof(SejmBodyResult))]
[JsonSerializable(typeof(CepikCountResult))]
[JsonSerializable(typeof(CepikDictionaryResult))]
[JsonSerializable(typeof(bool?))]
[JsonSerializable(typeof(PropertyPricesResult))]
internal sealed partial class McpJsonContext : JsonSerializerContext;

internal static class McpJson
{
    /// <summary>
    /// Output context that keeps Polish letters readable (no \u escapes) for the model. Nulls are written: the
    /// advertised outputSchema marks nullable positional record members as required.
    /// </summary>
    public static McpJsonContext Relaxed { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
