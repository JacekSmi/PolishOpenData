using System.Collections.Generic;
using PolishOpenData.Cepik;

namespace PolishOpenData.Mcp;

/// <summary>The query as it was run: effective dates, upper-cased filters.</summary>
internal sealed record CepikQueryView(
    string Voivodeship, string From, string To, string DateType, bool OnlyRegistered, string? Make, string? Fuel, string? VehicleType);

internal sealed record CepikCountView(string Code, string Name, long Count);

/// <summary>count_vehicle_registrations result.</summary>
internal sealed record CepikCountResult
{
    public required CepikQueryView Query { get; init; }

    public required IReadOnlyList<CepikCountView> Counts { get; init; }

    /// <summary>Sum of the voivodeships; only when the query was for all of them.</summary>
    public long? Total { get; init; }

    public required string Caveat { get; init; }

    public string? Hint { get; init; }

    public required string Source { get; init; }
}

/// <summary>list_vehicle_dictionary result.</summary>
internal sealed record CepikDictionaryResult
{
    public required string Dictionary { get; init; }

    /// <summary>All matches; <see cref="Entries"/> holds the first 50.</summary>
    public required int TotalMatches { get; init; }

    public required IReadOnlyList<CepikDictionaryEntry> Entries { get; init; }

    public required string Source { get; init; }
}
