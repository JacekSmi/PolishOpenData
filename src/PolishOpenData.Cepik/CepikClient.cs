using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using PolishOpenData.Internal;

namespace PolishOpenData.Cepik;

/// <summary>HttpClient-based implementation of <see cref="ICepikClient"/>.</summary>
public sealed class CepikClient : ICepikClient
{
    private const int MaxFilterLength = 100;

    private readonly CepikClientOptions _options;
    private readonly CepikTransport _transport;

    /// <summary>
    /// Creates a client. Give it an <see cref="HttpClient"/> whose handler has <c>UseCookies = false</c> and whose
    /// <see cref="HttpClient.Timeout"/> is <see cref="Timeout.InfiniteTimeSpan"/>: the client manages the balancer cookie
    /// and its own deadlines, and with a cookie container it may stay pinned to a hanging CEPiK node. Reuse one instance;
    /// only its own requests are serialised. The <paramref name="httpClient"/> is not disposed by this class.
    /// </summary>
    /// <exception cref="ArgumentException">The options are invalid.</exception>
    public CepikClient(HttpClient httpClient, CepikClientOptions? options = null)
        : this(httpClient, options ?? new CepikClientOptions(), new CepikClientState())
    {
    }

    internal CepikClient(HttpClient httpClient, CepikClientOptions options, CepikClientState state)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        options.Validate();
        _options = options;
        _transport = new CepikTransport(httpClient, options, state);
    }

    /// <inheritdoc/>
    public Task<CepikVehicleCount> CountVehiclesAsync(CepikVehicleQuery query, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <inheritdoc/>
    public Task<CepikNationalCount> CountVehiclesInAllVoivodeshipsAsync(CepikVehicleQuery query, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <inheritdoc/>
    public async Task<CepikPage<CepikVehicle>> GetVehiclesAsync(CepikVehicleQuery query, int page = 1, int limit = 100, CancellationToken cancellationToken = default)
    {
        ValidateQuery(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 500);

        using var deadline = new CancellationTokenSource(_options.OperationTimeout);
        var wire = await GetAsync(BuildVehiclesUrl(query, page, limit), CepikJson.Vehicles, cancellationToken, deadline.Token).ConfigureAwait(false);

        // limit + 1 is what CEPiK answers while it is still counting; a real count of that size cannot be told apart
        var count = wire.Meta?.Count is { } n && n != limit + 1 ? n : (long?)null;
        return CepikMapper.ToPage(wire, page, limit, count);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CepikDictionaryEntry>> GetDictionaryAsync(CepikDictionary dictionary, CancellationToken cancellationToken = default)
    {
        var name = dictionary switch
        {
            CepikDictionary.Voivodeships => "wojewodztwa",
            CepikDictionary.Makes => "marka",
            CepikDictionary.Fuels => "rodzaj-paliwa",
            CepikDictionary.VehicleTypes => "rodzaj-pojazdu",
            CepikDictionary.Origins => "pochodzenie-pojazdu",
            CepikDictionary.ProductionMethods => "sposob-produkcji",
            _ => throw new ArgumentOutOfRangeException(nameof(dictionary), dictionary, "Unknown dictionary value."),
        };

        using var deadline = new CancellationTokenSource(_options.OperationTimeout);
        var wire = await GetAsync("slowniki/" + name, CepikJson.Dictionary, cancellationToken, deadline.Token).ConfigureAwait(false);
        return CepikMapper.ToEntries(wire);
    }

#pragma warning disable CA1822 // part of the client, kept an instance member
    internal string BuildVehiclesUrl(CepikVehicleQuery q, int page, int limit)
    {
        var url = new StringBuilder("pojazdy?wojewodztwo=").Append(q.Voivodeship.ToCode())
            .Append("&data-od=").Append(Date(q.From));
        if (q.To is { } to)
        {
            url.Append("&data-do=").Append(Date(to));
        }

        url.Append("&typ-daty=").Append(Number((int)q.DateType))
            .Append("&tylko-zarejestrowane=").Append(q.OnlyRegistered ? "true" : "false");
        foreach (var (_, filter, value) in TextFilters(q))
        {
            if (value is not null)
            {
                AppendFilter(url, filter, value.Trim().ToUpperInvariant());
            }
        }

        if (q.ProductionYear is { } year)
        {
            AppendFilter(url, "rok-produkcji", Number(year));
        }

        return url.Append("&limit=").Append(Number(limit)).Append("&page=").Append(Number(page)).ToString();
    }
#pragma warning restore CA1822

    private static (string Property, string Filter, string? Value)[] TextFilters(CepikVehicleQuery q) =>
    [
        (nameof(q.Make), "marka", q.Make),
        (nameof(q.Fuel), "rodzaj-paliwa", q.Fuel),
        (nameof(q.VehicleType), "rodzaj-pojazdu", q.VehicleType),
        (nameof(q.Origin), "pochodzenie-pojazdu", q.Origin),
        (nameof(q.Model), "model", q.Model),
    ];

    private static void AppendFilter(StringBuilder url, string filter, string value) =>
        url.Append('&').Append(Uri.EscapeDataString("filter[" + filter + "]")).Append('=').Append(Uri.EscapeDataString(value));

    private static string Date(DateOnly date) => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static void ValidateQuery(CepikVehicleQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!CepikVoivodeships.All.Contains(query.Voivodeship))
        {
            throw Invalid(nameof(query.Voivodeship), "Unknown voivodeship value.");
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        if (query.To < query.From)
        {
            throw Invalid(nameof(query.To), "To must not be before From.");
        }

        if (query.From > today)
        {
            throw Invalid(nameof(query.From), "From must not be in the future.");
        }

        if ((query.To ?? today) > query.From.AddYears(2))
        {
            throw Invalid(nameof(query.To), "The period must not be longer than 2 years; To (today when omitted) is at most From.AddYears(2).");
        }

        foreach (var (property, _, value) in TextFilters(query))
        {
            if (value is null)
            {
                continue;
            }

            var text = value.Trim();
            if (text.Length is 0 or > MaxFilterLength || text.Any(char.IsControl))
            {
                throw new ArgumentException($"{property} must have 1 to {MaxFilterLength} characters and no control characters.", property);
            }
        }

        if (query.ProductionYear is < 1900 or > 2100)
        {
            throw Invalid(nameof(query.ProductionYear), "ProductionYear must be between 1900 and 2100.");
        }
    }

    private static ArgumentOutOfRangeException Invalid(string parameter, string message) => new(parameter, message);

    private async Task<T> GetAsync<T>(string url, JsonTypeInfo<T> typeInfo, CancellationToken callerToken, CancellationToken deadlineToken)
        where T : class
    {
        var body = await _transport.GetAsync(url, callerToken, deadlineToken).ConfigureAwait(false);
        JsonException? error = null;
        try
        {
            // a stream (not a span) so that a UTF-8 byte order mark is skipped
            using var stream = new MemoryStream(body, writable: false);
            if (JsonSerializer.Deserialize(stream, typeInfo) is { } value)
            {
                return value;
            }
        }
        catch (JsonException exception)
        {
            error = exception;
        }

        throw new PolishOpenDataApiException(
            "CEPiK returned a response that could not be read." + (error is null ? string.Empty : " " + error.Message),
            HttpStatusCode.OK,
            null,
            HttpHelpers.Snippet(body),
            error);
    }
}
