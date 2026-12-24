using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using PolishOpenData.Cepik;

namespace PolishOpenData.SmokeTests;

/// <summary>
/// The CEPiK client against the live API (gated by <see cref="Live"/>; anonymous, no key). Six queries (the dictionary and five
/// counts), 6 to about 11 requests, more on retries: every count uses the same week, and CEPiK may answer a first count with a
/// placeholder that has to be asked again.
/// </summary>
public sealed class CepikLiveTests
{
    [Fact(Timeout = Live.TestTimeout)]
    public async Task Voivodeships_DictionaryHas17Entries() => await RunAsync(async (cepik, ct) =>
        Assert.Equal(17, (await cepik.GetDictionaryAsync(CepikDictionary.Voivodeships, ct)).Count), TestContext.Current.CancellationToken);

    [Fact(Timeout = Live.TestTimeout)]
    public async Task Opolskie_LastFullWeek_CountIsPositive() => await RunAsync(async (cepik, ct) =>
        Assert.True((await cepik.CountVehiclesAsync(LastFullWeek(), ct)).Count > 0), TestContext.Current.CancellationToken);

    [Fact(Timeout = Live.TestTimeout)]
    public async Task Opolskie_ElectricCount_IsAtMostTheUnfilteredCount() => await RunAsync(async (cepik, ct) =>
    {
        var all = await cepik.CountVehiclesAsync(LastFullWeek(), ct);
        var electric = await cepik.CountVehiclesAsync(LastFullWeek() with { Fuel = "ENERGIA ELEKTRYCZNA" }, ct);
        Assert.InRange(electric.Count, 0, all.Count);
    }, TestContext.Current.CancellationToken);

    [Fact(Timeout = Live.TestTimeout)]
    public async Task Opolskie_PassengerCarCount_IsPositive() => await RunAsync(async (cepik, ct) =>
        Assert.True((await cepik.CountVehiclesAsync(LastFullWeek() with { VehicleType = "SAMOCHÓD OSOBOWY" }, ct)).Count > 0), TestContext.Current.CancellationToken);

    [Fact(Timeout = Live.TestTimeout)]
    public async Task NotDetermined_LastFullWeek_CountIsNotNegative() => await RunAsync(async (cepik, ct) =>
        Assert.True((await cepik.CountVehiclesAsync(LastFullWeek() with { Voivodeship = CepikVoivodeship.Unknown }, ct)).Count >= 0), TestContext.Current.CancellationToken);

    // Monday to Sunday of the week before this one.
    private static CepikVehicleQuery LastFullWeek()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var sunday = today.AddDays(today.DayOfWeek == DayOfWeek.Sunday ? -7 : -(int)today.DayOfWeek);
        return new CepikVehicleQuery(CepikVoivodeship.Opolskie, sunday.AddDays(-6)) { To = sunday };
    }

    private static async Task RunAsync(Func<ICepikClient, CancellationToken, Task> test, CancellationToken ct)
    {
        Live.SkipUnlessEnabled();
        var services = new ServiceCollection();
        services.AddCepikClient();   // the handler without cookies and the client's own deadlines
        await using var provider = services.BuildServiceProvider();

        try
        {
            await test(provider.GetRequiredService<ICepikClient>(), ct);
        }
        catch (QuotaExceededException ex)
        {
            Live.SkipOnQuota(ex);
        }
        catch (HttpRequestException ex)
        {
            Assert.Skip("CEPiK did not answer: " + ex.Message);
        }
        catch (PolishOpenDataApiException ex)
        {
            Live.SkipOnTransient(ex, ct);
            throw;
        }
    }
}
