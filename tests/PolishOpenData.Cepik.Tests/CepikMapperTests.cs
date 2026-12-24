using System;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PolishOpenData.Tests.Shared;

namespace PolishOpenData.Cepik.Tests;

public class CepikMapperTests
{
    private static T Read<T>(string fixture, JsonTypeInfo<T> info) => JsonSerializer.Deserialize(Fixture.Read(fixture), info)!;

    private static CepikVehicle Vehicle(string attributes) =>
        CepikMapper.ToPage(
            JsonSerializer.Deserialize("{\"data\":[{\"id\":\"1\",\"attributes\":{" + attributes + "}}]}", CepikJson.Vehicles)!, 1, 1, null).Items[0];

    [Fact]
    public void Page_MapsTheThreeVehicles()
    {
        var wire = Read("cepik/vehicles-page.json", CepikJson.Vehicles);

        var page = CepikMapper.ToPage(wire, 1, 3, wire.Meta!.Count);

        Assert.Equal(1161, page.Count);
        Assert.Equal(1, page.Page);
        Assert.Equal(3, page.Limit);
        Assert.EndsWith("&page=387&typ-daty=1&tylko-zarejestrowane=true&pokaz-wszystkie-pola=false", wire.Links!.Last, StringComparison.Ordinal);
        Assert.Equal(3, page.Items.Count);
        Assert.Equal(
            new CepikVehicle(
                "7259051309360682", "PEUGEOT", "408", "F", "P", "13", "SAMOCHÓD OSOBOWY", "NOWY ZAKUPIONY W KRAJU", 2026,
                new DateOnly(2026, 12, 1), 1199.0, 1463, "BENZYNA", CepikVoivodeship.Opolskie),
            page.Items[0]);
        Assert.Null(page.Items[1].Fuel);
        Assert.Null(page.Items[1].EngineCapacityCm3);
    }

    [Fact]
    public void Vehicle_UnparsableYearOrDate_IsNullNotAnException()
    {
        var vehicle = Vehicle("\"rok-produkcji\":\"ab\",\"data-pierwszej-rejestracji-w-kraju\":\"2026-13-40\"");

        Assert.Null(vehicle.ProductionYear);
        Assert.Null(vehicle.FirstRegistrationInPoland);
    }

    [Theory]
    [InlineData("XX")]
    [InlineData("99")]
    public void Vehicle_UnknownVoivodeshipCode_IsUnknown(string code) =>
        Assert.Equal(CepikVoivodeship.Unknown, Vehicle($"\"wojewodztwo-kod\":\"{code}\"").Voivodeship);

    [Fact]
    public void Dictionary_Fuels_HasKeysWithoutValues()
    {
        var entries = CepikMapper.ToEntries(Read("cepik/dictionary-fuels.json", CepikJson.Dictionary));

        Assert.Equal(12, entries.Count);
        Assert.Equal(new CepikDictionaryEntry("BENZYNA", null), entries[0]);
    }

    [Fact]
    public void Dictionary_Voivodeships_HasKeysAndValues()
    {
        var entries = CepikMapper.ToEntries(Read("cepik/dictionary-voivodeships.json", CepikJson.Dictionary));

        Assert.Equal(17, entries.Count);
        Assert.Equal(new CepikDictionaryEntry("02", "DOLNOŚLĄSKIE"), entries[0]);
    }

    [Fact]
    public void Error_ReadsCodeAndReason()
    {
        var error = Read("cepik/error-limit-400.json", CepikJson.Errors).Errors![0];

        Assert.Equal("API-ERR-100002", error.ErrorCode);
        Assert.StartsWith("Parametry: limit", error.ErrorReason, StringComparison.Ordinal);
    }

    [Fact]
    public void Error_UnknownValue_ReadsCode100012() =>
        Assert.Equal("API-ERR-100012", Read("cepik/error-unknown-value-400.json", CepikJson.Errors).Errors![0].ErrorCode);
}
