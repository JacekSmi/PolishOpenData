using System;
using System.Net.Http;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace PolishOpenData.Cepik;

/// <summary>Dependency-injection registration for <see cref="ICepikClient"/>.</summary>
public static class CepikServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ICepikClient"/> as a typed HttpClient. Every resolved client shares one singleton state, so one
    /// request at a time reaches CEPiK. The primary handler keeps no cookies and <see cref="HttpClient.Timeout"/> is
    /// infinite, because the client manages the balancer cookie and its own deadlines. A registered <see cref="TimeProvider"/>,
    /// if any, says what "today" is. Returns the builder; do not add
    /// retries or timeouts to it, the client has its own (see <see cref="CepikClientOptions"/>).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Sets the options.</param>
    /// <exception cref="ArgumentException">The options are invalid.</exception>
    public static IHttpClientBuilder AddCepikClient(this IServiceCollection services, Action<CepikClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = new CepikClientOptions();
        configure?.Invoke(options);
        options.Validate();
        services.TryAddSingleton<CepikClientState>();
        return services.AddHttpClient<ICepikClient, CepikClient>((httpClient, sp) =>
                new CepikClient(httpClient, options, sp.GetRequiredService<CepikClientState>(), sp.GetService<TimeProvider>()))
            .ConfigureHttpClient(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false });
    }
}
