using System;
using System.Collections.Generic;
using System.Globalization;

namespace PolishOpenData.Cepik;

// CEPiK records are often incomplete: a missing field, or a text field that does not parse, is null. A JSON value of the
// wrong type throws while deserialising, and the client reports the whole answer as unreadable.
internal static class CepikMapper
{
    public static CepikPage<CepikVehicle> ToPage(VehicleListWire w, int page, int limit, long? count)
    {
        var items = new List<CepikVehicle>();
        foreach (var v in w.Data ?? [])
        {
            items.Add(ToVehicle(v));
        }

        return new CepikPage<CepikVehicle>(items, page, limit, count);
    }

    public static IReadOnlyList<CepikDictionaryEntry> ToEntries(DictionaryWire w)
    {
        var entries = new List<CepikDictionaryEntry>();
        foreach (var e in w.Data?.Attributes?.Entries ?? [])
        {
            entries.Add(new CepikDictionaryEntry(e.Key ?? string.Empty, e.Value));
        }

        return entries;
    }

    private static CepikVehicle ToVehicle(VehicleWire v)
    {
        var a = v.Attributes ?? new VehicleAttributesWire();
        return new CepikVehicle(
            v.Id ?? string.Empty,
            a.Make,
            a.Model,
            a.Type,
            a.Variant,
            a.Category,
            a.VehicleType,
            a.Origin,
            int.TryParse(a.ProductionYear, NumberStyles.None, CultureInfo.InvariantCulture, out var year) ? year : null,
            DateTime.TryParseExact(a.FirstRegistrationInPoland, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? DateOnly.FromDateTime(date)
                : null,
            a.EngineCapacityCm3,
            a.KerbWeightKg,
            a.Fuel,
            CepikVoivodeships.TryParse(a.VoivodeshipCode, out var voivodeship) ? voivodeship : CepikVoivodeship.Unknown);
    }
}
