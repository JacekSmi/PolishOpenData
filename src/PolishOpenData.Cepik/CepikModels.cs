using System;
using System.Collections.Generic;

namespace PolishOpenData.Cepik;

/// <summary>Which date the period of a vehicle query applies to.</summary>
public enum CepikDateType
{
    /// <summary>Date of the first registration.</summary>
    FirstRegistration = 1,

    /// <summary>Date of the last registration.</summary>
    LastRegistration = 2,
}

/// <summary>A CEPiK dictionary.</summary>
#pragma warning disable CA1711 // it names CEPiK's "słowniki", not a .NET dictionary type
public enum CepikDictionary
#pragma warning restore CA1711
{
    /// <summary>Voivodeship codes.</summary>
    Voivodeships,

    /// <summary>Vehicle makes.</summary>
    Makes,

    /// <summary>Fuel types.</summary>
    Fuels,

    /// <summary>Vehicle types.</summary>
    VehicleTypes,

    /// <summary>Vehicle origins.</summary>
    Origins,

    /// <summary>Production methods.</summary>
    ProductionMethods,
}

/// <summary>
/// A query for registered vehicles. National queries ignore <see cref="Voivodeship"/> and ask for every voivodeship in turn.
/// </summary>
/// <param name="Voivodeship">Voivodeship of registration.</param>
/// <param name="From">First day of the period.</param>
public sealed record CepikVehicleQuery(CepikVoivodeship Voivodeship, DateOnly From)
{
    /// <summary>Last day of the period, or null to leave it to the API.</summary>
    public DateOnly? To { get; init; }

    /// <summary>Which date the period applies to. Default first registration.</summary>
    public CepikDateType DateType { get; init; } = CepikDateType.FirstRegistration;

    /// <summary>Only vehicles that are registered now. Default true.</summary>
    public bool OnlyRegistered { get; init; } = true;

    /// <summary>Make, as in the makes dictionary, or null.</summary>
    public string? Make { get; init; }

    /// <summary>Fuel, as in the fuels dictionary, or null.</summary>
    public string? Fuel { get; init; }

    /// <summary>Vehicle type, as in the vehicle types dictionary, or null.</summary>
    public string? VehicleType { get; init; }

    /// <summary>Origin, as in the origins dictionary, or null.</summary>
    public string? Origin { get; init; }

    /// <summary>Model, or null.</summary>
    public string? Model { get; init; }

    /// <summary>Production year, or null.</summary>
    public int? ProductionYear { get; init; }
}

/// <summary>A vehicle with its technical fields.</summary>
/// <param name="Id">CEPiK record id.</param>
/// <param name="Make">Make, or null.</param>
/// <param name="Model">Model, or null.</param>
/// <param name="Type">Manufacturer's type, or null.</param>
/// <param name="Variant">Variant, or null.</param>
/// <param name="Category">Vehicle category, or null.</param>
/// <param name="VehicleType">Kind of vehicle, e.g. passenger car, or null.</param>
/// <param name="Origin">Origin, or null.</param>
/// <param name="ProductionYear">Production year, or null.</param>
/// <param name="FirstRegistrationInPoland">Date of the first registration in Poland, or null.</param>
/// <param name="EngineCapacityCm3">Engine capacity in cm³, or null.</param>
/// <param name="KerbWeightKg">Kerb weight in kg, or null.</param>
/// <param name="Fuel">Fuel, or null.</param>
/// <param name="Voivodeship">Voivodeship of registration.</param>
public sealed record CepikVehicle(
    string Id,
    string? Make,
    string? Model,
    string? Type,
    string? Variant,
    string? Category,
    string? VehicleType,
    string? Origin,
    int? ProductionYear,
    DateOnly? FirstRegistrationInPoland,
    double? EngineCapacityCm3,
    int? KerbWeightKg,
    string? Fuel,
    CepikVoivodeship Voivodeship);

/// <summary>One page of results.</summary>
/// <typeparam name="T">Item type.</typeparam>
/// <param name="Items">Items of the page.</param>
/// <param name="Page">Page number.</param>
/// <param name="Limit">Page size asked for.</param>
/// <param name="Count">Total number of matches, or null when not known.</param>
public sealed record CepikPage<T>(IReadOnlyList<T> Items, int Page, int Limit, long? Count);

/// <summary>A dictionary entry.</summary>
/// <param name="Key">Key.</param>
/// <param name="Value">Value, or null.</param>
public sealed record CepikDictionaryEntry(string Key, string? Value);

/// <summary>Number of vehicles in one voivodeship.</summary>
/// <param name="Voivodeship">Voivodeship.</param>
/// <param name="From">First day of the period.</param>
/// <param name="To">Last day of the period.</param>
/// <param name="Count">Number of vehicles.</param>
public sealed record CepikVehicleCount(CepikVoivodeship Voivodeship, DateOnly From, DateOnly To, long Count);

/// <summary>Number of vehicles in the whole country.</summary>
/// <param name="From">First day of the period.</param>
/// <param name="To">Last day of the period.</param>
/// <param name="ByVoivodeship">Counts by voivodeship.</param>
/// <param name="Total">Sum of the counts.</param>
public sealed record CepikNationalCount(DateOnly From, DateOnly To, IReadOnlyList<CepikVehicleCount> ByVoivodeship, long Total);
