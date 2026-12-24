using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using PolishOpenData.Tests.Shared;

namespace PolishOpenData.Cepik.Tests;

public class CepikServiceCollectionTests
{
    [Fact]
    public async Task AddCepikClient_ResolvesTwice_SharesState()
    {
        string? secondCookie = null;
        var calls = 0;
        var handler = new StubHttpMessageHandler(request =>
        {
            var response = StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"data\":{\"attributes\":{\"dostepne-rekordy-slownika\":[]}}}");
            if (++calls == 1)
            {
                response.Headers.TryAddWithoutValidation("Set-Cookie", "BIGipServer~x=abc; path=/");
            }
            else if (request.Headers.TryGetValues("Cookie", out var cookies))
            {
                secondCookie = string.Join("; ", cookies);
            }

            return response;
        });
        var services = new ServiceCollection();
        services.AddCepikClient().ConfigurePrimaryHttpMessageHandler(() => handler);
        using var provider = services.BuildServiceProvider();
        var first = provider.GetRequiredService<ICepikClient>();
        var second = provider.GetRequiredService<ICepikClient>();

        await first.GetDictionaryAsync(CepikDictionary.Fuels, TestContext.Current.CancellationToken);
        await second.GetDictionaryAsync(CepikDictionary.Fuels, TestContext.Current.CancellationToken);

        Assert.NotSame(first, second);
        Assert.Equal("BIGipServer~x=abc", secondCookie);
    }

    [Fact]
    public void AddCepikClient_UsesNoCookieContainer()
    {
        var services = new ServiceCollection();
        var name = services.AddCepikClient().Name;
        using var provider = services.BuildServiceProvider();

        var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(name);
        while (handler is DelegatingHandler delegating)
        {
            handler = delegating.InnerHandler!;
        }

        Assert.False(Assert.IsType<HttpClientHandler>(handler).UseCookies);
        Assert.Equal(System.Threading.Timeout.InfiniteTimeSpan, provider.GetRequiredService<IHttpClientFactory>().CreateClient(name).Timeout);
    }

    [Fact]
    public void AddCepikClient_InvalidOptions_ThrowsAtRegistration() =>
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddCepikClient(o => o.MaxAttempts = 0));
}
