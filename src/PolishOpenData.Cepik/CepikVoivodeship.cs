using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PolishOpenData.Cepik;

/// <summary>Voivodeship as CEPiK codes it; the value is the numeric TERYT code.</summary>
public enum CepikVoivodeship
{
    /// <summary>Not determined (nieokreślone), code <c>XX</c>.</summary>
    Unknown = 0,

    /// <summary>dolnośląskie (02).</summary>
    Dolnoslaskie = 2,

    /// <summary>kujawsko-pomorskie (04).</summary>
    KujawskoPomorskie = 4,

    /// <summary>lubelskie (06).</summary>
    Lubelskie = 6,

    /// <summary>lubuskie (08).</summary>
    Lubuskie = 8,

    /// <summary>łódzkie (10).</summary>
    Lodzkie = 10,

    /// <summary>małopolskie (12).</summary>
    Malopolskie = 12,

    /// <summary>mazowieckie (14).</summary>
    Mazowieckie = 14,

    /// <summary>opolskie (16).</summary>
    Opolskie = 16,

    /// <summary>podkarpackie (18).</summary>
    Podkarpackie = 18,

    /// <summary>podlaskie (20).</summary>
    Podlaskie = 20,

    /// <summary>pomorskie (22).</summary>
    Pomorskie = 22,

    /// <summary>śląskie (24).</summary>
    Slaskie = 24,

    /// <summary>świętokrzyskie (26).</summary>
    Swietokrzyskie = 26,

    /// <summary>warmińsko-mazurskie (28).</summary>
    WarminskoMazurskie = 28,

    /// <summary>wielkopolskie (30).</summary>
    Wielkopolskie = 30,

    /// <summary>zachodniopomorskie (32).</summary>
    Zachodniopomorskie = 32,
}

/// <summary>Codes and names of <see cref="CepikVoivodeship"/>.</summary>
public static class CepikVoivodeships
{
    /// <summary>All 17 values in code order, <see cref="CepikVoivodeship.Unknown"/> last.</summary>
    public static IReadOnlyList<CepikVoivodeship> All { get; } =
    [
        CepikVoivodeship.Dolnoslaskie, CepikVoivodeship.KujawskoPomorskie, CepikVoivodeship.Lubelskie, CepikVoivodeship.Lubuskie,
        CepikVoivodeship.Lodzkie, CepikVoivodeship.Malopolskie, CepikVoivodeship.Mazowieckie, CepikVoivodeship.Opolskie,
        CepikVoivodeship.Podkarpackie, CepikVoivodeship.Podlaskie, CepikVoivodeship.Pomorskie, CepikVoivodeship.Slaskie,
        CepikVoivodeship.Swietokrzyskie, CepikVoivodeship.WarminskoMazurskie, CepikVoivodeship.Wielkopolskie,
        CepikVoivodeship.Zachodniopomorskie, CepikVoivodeship.Unknown,
    ];

    /// <summary>The CEPiK code: <c>02</c> to <c>32</c>, or <c>XX</c> for <see cref="CepikVoivodeship.Unknown"/>.</summary>
    /// <param name="v">Voivodeship.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined member.</exception>
    public static string ToCode(this CepikVoivodeship v)
    {
        if (!All.Contains(v))
        {
            throw new ArgumentOutOfRangeException(nameof(v), v, "Unknown voivodeship value.");
        }

        return v == CepikVoivodeship.Unknown ? "XX" : ((int)v).ToString("00", CultureInfo.InvariantCulture);
    }

    /// <summary>The Polish name in lower case, e.g. <c>dolnośląskie</c>; <c>nieokreślone</c> for unknown.</summary>
    /// <param name="v">Voivodeship.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined member.</exception>
    public static string PolishName(this CepikVoivodeship v) => v switch
    {
        CepikVoivodeship.Unknown => "nieokreślone",
        CepikVoivodeship.Dolnoslaskie => "dolnośląskie",
        CepikVoivodeship.KujawskoPomorskie => "kujawsko-pomorskie",
        CepikVoivodeship.Lubelskie => "lubelskie",
        CepikVoivodeship.Lubuskie => "lubuskie",
        CepikVoivodeship.Lodzkie => "łódzkie",
        CepikVoivodeship.Malopolskie => "małopolskie",
        CepikVoivodeship.Mazowieckie => "mazowieckie",
        CepikVoivodeship.Opolskie => "opolskie",
        CepikVoivodeship.Podkarpackie => "podkarpackie",
        CepikVoivodeship.Podlaskie => "podlaskie",
        CepikVoivodeship.Pomorskie => "pomorskie",
        CepikVoivodeship.Slaskie => "śląskie",
        CepikVoivodeship.Swietokrzyskie => "świętokrzyskie",
        CepikVoivodeship.WarminskoMazurskie => "warmińsko-mazurskie",
        CepikVoivodeship.Wielkopolskie => "wielkopolskie",
        CepikVoivodeship.Zachodniopomorskie => "zachodniopomorskie",
        _ => throw new ArgumentOutOfRangeException(nameof(v), v, "Unknown voivodeship value."),
    };

    /// <summary>
    /// Reads a CEPiK code (<c>02</c> to <c>32</c>, <c>XX</c>) or a Polish name, ignoring case, diacritics, surrounding
    /// whitespace and a leading "województwo ".
    /// </summary>
    /// <param name="text">Code or name.</param>
    /// <param name="v">
    /// The voivodeship; <see cref="CepikVoivodeship.Unknown"/> when the method returns false, which is also the successful
    /// result for <c>XX</c>, so check the return value.
    /// </param>
    /// <returns>True when the text was recognised.</returns>
    public static bool TryParse(string? text, out CepikVoivodeship v)
    {
        v = CepikVoivodeship.Unknown;

        if (text is null)
        {
            return false;
        }

        const string Prefix = "WOJEWODZTWO ";
        var key = Fold(text);
        if (key.StartsWith(Prefix, StringComparison.Ordinal))
        {
            key = key.Substring(Prefix.Length).Trim();
        }

        foreach (var candidate in All)
        {
            if (key == candidate.ToCode() || key == Fold(candidate.PolishName()))
            {
                v = candidate;
                return true;
            }
        }

        return false;
    }

    private static string Fold(string text)
    {
        // Not string.Normalize: under invariant globalization it returns the text unchanged.
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Trim().ToUpperInvariant())
        {
            // Skipping the marks handles already-decomposed input.
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(c switch
            {
                'Ą' => 'A',
                'Ć' => 'C',
                'Ę' => 'E',
                'Ł' => 'L',
                'Ń' => 'N',
                'Ó' => 'O',
                'Ś' => 'S',
                'Ź' or 'Ż' => 'Z',
                _ => c,
            });
        }

        return builder.ToString();
    }
}
