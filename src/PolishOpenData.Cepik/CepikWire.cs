using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PolishOpenData.Cepik;

internal sealed class VehicleListWire
{
    public List<VehicleWire>? Data { get; set; }

    public VehicleMetaWire? Meta { get; set; }

    public VehicleLinksWire? Links { get; set; }
}

internal sealed class VehicleMetaWire
{
    public long? Count { get; set; }
}

internal sealed class VehicleLinksWire
{
    public string? Last { get; set; }
}

internal sealed class VehicleWire
{
    public string? Id { get; set; }

    public VehicleAttributesWire? Attributes { get; set; }
}

internal sealed class VehicleAttributesWire
{
    [JsonPropertyName("marka")]
    public string? Make { get; set; }

    [JsonPropertyName("kategoria-pojazdu")]
    public string? Category { get; set; }

    [JsonPropertyName("typ")]
    public string? Type { get; set; }

    [JsonPropertyName("model")]
    public string? Model { get; set; }

    [JsonPropertyName("wariant")]
    public string? Variant { get; set; }

    [JsonPropertyName("rodzaj-pojazdu")]
    public string? VehicleType { get; set; }

    [JsonPropertyName("pochodzenie-pojazdu")]
    public string? Origin { get; set; }

    [JsonPropertyName("rok-produkcji")]
    public string? ProductionYear { get; set; }

    [JsonPropertyName("data-pierwszej-rejestracji-w-kraju")]
    public string? FirstRegistrationInPoland { get; set; }

    [JsonPropertyName("pojemnosc-skokowa-silnika")]
    public double? EngineCapacityCm3 { get; set; }

    [JsonPropertyName("masa-wlasna")]
    public int? KerbWeightKg { get; set; }

    [JsonPropertyName("rodzaj-paliwa")]
    public string? Fuel { get; set; }

    [JsonPropertyName("wojewodztwo-kod")]
    public string? VoivodeshipCode { get; set; }
}

internal sealed class DictionaryWire
{
    public DictionaryDataWire? Data { get; set; }
}

internal sealed class DictionaryDataWire
{
    public DictionaryAttributesWire? Attributes { get; set; }
}

internal sealed class DictionaryAttributesWire
{
    [JsonPropertyName("dostepne-rekordy-slownika")]
    public List<DictionaryEntryWire>? Entries { get; set; }
}

internal sealed class DictionaryEntryWire
{
    [JsonPropertyName("klucz-slownika")]
    public string? Key { get; set; }

    [JsonPropertyName("wartosc-slownika")]
    public string? Value { get; set; }
}

internal sealed class ErrorWire
{
    public List<ErrorItemWire>? Errors { get; set; }
}

internal sealed class ErrorItemWire
{
    [JsonPropertyName("error-code")]
    public string? ErrorCode { get; set; }

    [JsonPropertyName("error-reason")]
    public string? ErrorReason { get; set; }
}

#if NET
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(VehicleListWire))]
[JsonSerializable(typeof(DictionaryWire))]
[JsonSerializable(typeof(ErrorWire))]
internal sealed partial class CepikJsonContext : JsonSerializerContext;
#endif

/// <summary>Type infos: source-generated on .NET, reflection on netstandard2.0.</summary>
internal static class CepikJson
{
#if NET
    public static JsonTypeInfo<VehicleListWire> Vehicles => CepikJsonContext.Default.VehicleListWire;

    public static JsonTypeInfo<DictionaryWire> Dictionary => CepikJsonContext.Default.DictionaryWire;

    public static JsonTypeInfo<ErrorWire> Errors => CepikJsonContext.Default.ErrorWire;
#else
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    private static JsonTypeInfo<T> Info<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));

    public static JsonTypeInfo<VehicleListWire> Vehicles { get; } = Info<VehicleListWire>();

    public static JsonTypeInfo<DictionaryWire> Dictionary { get; } = Info<DictionaryWire>();

    public static JsonTypeInfo<ErrorWire> Errors { get; } = Info<ErrorWire>();
#endif
}
