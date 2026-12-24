using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PolishOpenData.Cepik;

/// <summary>
/// Client of the public CEPiK vehicle API. A query covers one voivodeship and a period of at most 2 years
/// (<see cref="CepikVehicleQuery.To"/> no later than <c>From.AddYears(2)</c>). CEPiK limits parallel connections for all its
/// users, so each client sends one request at a time (clients registered with <c>AddCepikClient</c> share one queue), and it
/// can be slow or not answer at all.
/// </summary>
/// <remarks>
/// Every method throws <see cref="System.ArgumentException"/> (or its subclass
/// <see cref="System.ArgumentOutOfRangeException"/>) before any request when an argument is invalid,
/// <see cref="QuotaExceededException"/> when CEPiK keeps answering HTTP 429 until the operation deadline,
/// <see cref="System.Net.Http.HttpRequestException"/> when it does not answer in time,
/// <see cref="PolishOpenDataApiException"/> when it rejects the request or its answer cannot be read, and
/// <see cref="System.OperationCanceledException"/> when the caller cancels.
/// </remarks>
public interface ICepikClient
{
    /// <summary>
    /// Counts the vehicles of one voivodeship. CEPiK first answers with a placeholder while it is still counting, so the
    /// client may have to ask several times; a count that is still not ready is a transient
    /// <see cref="PolishOpenDataApiException"/> with code <c>count-not-ready</c>.
    /// </summary>
    /// <param name="query">What to count.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<CepikVehicleCount> CountVehiclesAsync(CepikVehicleQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the vehicles in every voivodeship; <see cref="CepikVehicleQuery.Voivodeship"/> is ignored. This costs at least
    /// 17 requests, one at a time, and can take minutes (<see cref="CepikClientOptions.NationalOperationTimeout"/>).
    /// </summary>
    /// <param name="query">What to count.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<CepikNationalCount> CountVehiclesInAllVoivodeshipsAsync(CepikVehicleQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of vehicles. <see cref="CepikPage{T}.Count"/> is null when CEPiK had not finished counting; use
    /// <see cref="CountVehiclesAsync"/> for a reliable number.
    /// </summary>
    /// <param name="query">What to look for.</param>
    /// <param name="page">Page number, from 1.</param>
    /// <param name="limit">Page size, 1 to 500.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<CepikPage<CepikVehicle>> GetVehiclesAsync(CepikVehicleQuery query, int page = 1, int limit = 100, CancellationToken cancellationToken = default);

    /// <summary>Reads a CEPiK dictionary, e.g. the makes accepted by <see cref="CepikVehicleQuery.Make"/>.</summary>
    /// <param name="dictionary">Which dictionary.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<CepikDictionaryEntry>> GetDictionaryAsync(CepikDictionary dictionary, CancellationToken cancellationToken = default);
}
