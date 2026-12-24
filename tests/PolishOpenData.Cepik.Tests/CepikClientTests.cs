using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using PolishOpenData.Internal;
using PolishOpenData.Tests.Shared;

namespace PolishOpenData.Cepik.Tests;

public class CepikClientTests
{
    private static readonly DateOnly Today = WarsawTime.Today(TimeProvider.System);

    private static readonly CepikVehicleQuery Query = new(CepikVoivodeship.Opolskie, new DateOnly(2026, 11, 1))
    {
        To = new DateOnly(2026, 11, 30),
    };

    // Valid whatever the clock says.
    private static readonly CepikVehicleQuery Recent = new(CepikVoivodeship.Opolskie, Today.AddDays(-30));

    private static (CepikClient Client, StubHttpMessageHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage>? respond = null)
    {
        var handler = new StubHttpMessageHandler(respond ?? (_ => StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"data\":[]}")));
        return (new CepikClient(new HttpClient(handler)), handler);
    }

    private static string Url(CepikVehicleQuery query, int page = 1, int limit = 1) => Create().Client.BuildVehiclesUrl(query, page, limit);

    private static async Task<T> Rejected<T>(string parameter, CepikVehicleQuery query, int page = 1, int limit = 100)
        where T : ArgumentException
    {
        var (client, handler) = Create();
        var exception = await Assert.ThrowsAsync<T>(() => client.GetVehiclesAsync(query, page, limit, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(parameter, exception.ParamName);
        Assert.Empty(handler.Requests);
        return exception;
    }

    private static async Task Accepted(CepikVehicleQuery query, int page = 1, int limit = 100)
    {
        var (client, handler) = Create();
        await client.GetVehiclesAsync(query, page, limit, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void Url_HasRequiredParametersInOrder() =>
        Assert.Equal(
            "pojazdy?wojewodztwo=16&data-od=20261101&data-do=20261130&typ-daty=1&tylko-zarejestrowane=true&filter%5Bmarka%5D=TOYOTA&limit=1&page=1",
            Url(Query with { Make = " toyota " }));

    [Fact]
    public void Url_OmitsDataDoWhenToIsNull() =>
        Assert.Equal(
            "pojazdy?wojewodztwo=16&data-od=20261101&typ-daty=1&tylko-zarejestrowane=true&limit=100&page=3",
            Url(Query with { To = null }, page: 3, limit: 100));

    [Fact]
    public void Url_EncodesSpacesAndPolishLetters()
    {
        var url = Url(Query with { Fuel = "energia elektryczna", VehicleType = "samochód osobowy" });

        Assert.Contains("&filter%5Brodzaj-paliwa%5D=ENERGIA%20ELEKTRYCZNA&", url, StringComparison.Ordinal);
        Assert.Contains("&filter%5Brodzaj-pojazdu%5D=SAMOCH%C3%93D%20OSOBOWY&", url, StringComparison.Ordinal);
    }

    [Fact]
    public void Url_HasAllFiltersInOrder() =>
        Assert.Contains(
            "&filter%5Bmarka%5D=A&filter%5Brodzaj-paliwa%5D=B&filter%5Brodzaj-pojazdu%5D=C&filter%5Bpochodzenie-pojazdu%5D=D&filter%5Bmodel%5D=E%26F&filter%5Brok-produkcji%5D=2020&limit=1",
            Url(Query with { Make = "a", Fuel = "b", VehicleType = "c", Origin = "d", Model = "e&f", ProductionYear = 2020 }),
            StringComparison.Ordinal);

    [Fact]
    public void Url_LastRegistrationAndAllVehicles() =>
        Assert.Contains(
            "&typ-daty=2&tylko-zarejestrowane=false&",
            Url(Query with { DateType = CepikDateType.LastRegistration, OnlyRegistered = false }),
            StringComparison.Ordinal);

    [Fact]
    public Task Validate_ToBeforeFrom_Throws() =>
        Rejected<ArgumentOutOfRangeException>("To", Recent with { To = Recent.From.AddDays(-1) });

    [Theory]
    [InlineData("2023-12-01", "2025-12-01", true)]
    [InlineData("2023-12-01", "2025-12-02", false)]
    [InlineData("2024-02-29", "2026-02-28", true)]
    [InlineData("2024-02-29", "2026-03-01", false)]
    public async Task Validate_WindowOverTwoYears_Throws(string from, string to, bool accepted)
    {
        var query = new CepikVehicleQuery(CepikVoivodeship.Opolskie, Date(from)) { To = Date(to) };
        if (accepted)
        {
            await Accepted(query);
        }
        else
        {
            await Rejected<ArgumentOutOfRangeException>("To", query);
        }
    }

    [Fact]
    public async Task Validate_ToOmitted_UsesTodayForTheWindow()
    {
        await Rejected<ArgumentOutOfRangeException>("To", new CepikVehicleQuery(CepikVoivodeship.Opolskie, Today.AddYears(-3)));
        await Accepted(new CepikVehicleQuery(CepikVoivodeship.Opolskie, Today.AddYears(-1)));
    }

    [Fact]
    public Task Validate_FromInTheFuture_Throws() =>
        Rejected<ArgumentOutOfRangeException>("From", new CepikVehicleQuery(CepikVoivodeship.Opolskie, Today.AddDays(1)));

    [Theory]
    [InlineData(1, 0, "limit")]
    [InlineData(1, 501, "limit")]
    [InlineData(0, 100, "page")]
    public Task Validate_LimitAndPage_Throw(int page, int limit, string parameter) =>
        Rejected<ArgumentOutOfRangeException>(parameter, Recent, page, limit);

    [Fact]
    public async Task Validate_FilterTooLongOrControlChars_Throws()
    {
        await Rejected<ArgumentException>("Make", Recent with { Make = "  " });
        await Rejected<ArgumentException>("Model", Recent with { Model = new string('a', 101) });
        await Rejected<ArgumentException>("Fuel", Recent with { Fuel = "a\nb" });
        await Rejected<ArgumentException>("VehicleType", Recent with { VehicleType = "a\u0000" });
        await Rejected<ArgumentException>("Origin", Recent with { Origin = string.Empty });
        await Accepted(Recent with { Model = " " + new string('a', 100) + " " });
    }

    [Theory]
    [InlineData(1899)]
    [InlineData(2101)]
    public Task Validate_ProductionYearOutOfRange_Throws(int year) =>
        Rejected<ArgumentOutOfRangeException>("ProductionYear", Recent with { ProductionYear = year });

    [Fact]
    public Task Validate_UndefinedVoivodeship_Throws() =>
        Rejected<ArgumentOutOfRangeException>("Voivodeship", Recent with { Voivodeship = (CepikVoivodeship)3 });

    [Fact]
    public async Task GetVehicles_MapsPageAndCount()
    {
        var (client, handler) = Create(_ => StubHttpMessageHandler.FromFixture(HttpStatusCode.OK, "cepik/vehicles-page.json"));

        var page = await client.GetVehiclesAsync(Recent, limit: 3, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, page.Items.Count);
        Assert.Equal(1161, page.Count);
        Assert.Equal(1, page.Page);
        Assert.Equal(3, page.Limit);
        Assert.Equal("https://api.cepik.gov.pl/" + client.BuildVehiclesUrl(Recent, 1, 3), Assert.Single(handler.Requests).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task GetVehicles_PlaceholderCount_IsNull()
    {
        var (client, _) = Create(_ => StubHttpMessageHandler.Json(
            HttpStatusCode.OK, "{\"data\":[],\"meta\":{\"count\":4},\"links\":{\"last\":\"https://api.cepik.gov.pl/pojazdy?limit=3&page=2\"}}"));

        var page = await client.GetVehiclesAsync(Recent, limit: 3, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(page.Count);
    }

    // On a later page CEPiK's "has more" estimate is page * limit + 1.
    [Theory]
    [InlineData(31, null)]
    [InlineData(11, null)]
    [InlineData(1161, 1161L)]
    [InlineData(-1, null)]   // nonsense: unknown, like a placeholder
    public async Task GetVehicles_LaterPagePlaceholderCount_IsNull(long count, long? expected)
    {
        var (client, _) = Create(_ => StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"data\":[],\"meta\":{\"count\":" + count + "}}"));

        var page = await client.GetVehiclesAsync(Recent, page: 3, limit: 10, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(expected, page.Count);
    }

    [Theory]
    [InlineData(CepikDictionary.Voivodeships, "wojewodztwa")]
    [InlineData(CepikDictionary.Makes, "marka")]
    [InlineData(CepikDictionary.Fuels, "rodzaj-paliwa")]
    [InlineData(CepikDictionary.VehicleTypes, "rodzaj-pojazdu")]
    [InlineData(CepikDictionary.Origins, "pochodzenie-pojazdu")]
    [InlineData(CepikDictionary.ProductionMethods, "sposob-produkcji")]
    public async Task GetDictionary_RequestsTheRightPath(CepikDictionary dictionary, string name)
    {
        var (client, handler) = Create(_ => StubHttpMessageHandler.FromFixture(HttpStatusCode.OK, "cepik/dictionary-fuels.json"));

        var entries = await client.GetDictionaryAsync(dictionary, TestContext.Current.CancellationToken);

        Assert.Equal(12, entries.Count);
        Assert.Equal("https://api.cepik.gov.pl/slowniki/" + name, Assert.Single(handler.Requests).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task GetDictionary_UndefinedValue_Throws()
    {
        var (client, handler) = Create();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetDictionaryAsync((CepikDictionary)99, TestContext.Current.CancellationToken));

        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("{\"data\":{}}")]
    [InlineData("[]")]   // HTML is a block page: CepikTransportTests.HtmlBlockPageOn200_ThrowsBlocked
    [InlineData("null")]
    [InlineData("{}")]
    public async Task UnexpectedSuccessBody_ThrowsApiException(string body)
    {
        var (client, _) = Create(_ => StubHttpMessageHandler.Json(HttpStatusCode.OK, body));

        var exception = await Assert.ThrowsAsync<PolishOpenDataApiException>(() => client.GetVehiclesAsync(Recent, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.OK, exception.StatusCode);
        Assert.Equal(body, exception.ResponseSnippet);
        Assert.True(body is "null" or "{}" || exception.InnerException is JsonException);
    }

    private static DateOnly Date(string text) =>
        DateOnly.FromDateTime(DateTime.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
}
