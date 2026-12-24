using System.Threading;

namespace PolishOpenData.Cepik;

/// <summary>
/// State shared by every client of one process (a DI singleton): the balancer cookie of the node that answered last and
/// the gate that lets one request at a time reach CEPiK.
/// </summary>
internal sealed class CepikClientState
{
    /// <summary>The <c>BIGipServer*</c> <c>name=value</c> pair to send, or null to let the balancer choose. Read and written under <see cref="Gate"/>.</summary>
    internal string? NodeCookie;

    internal SemaphoreSlim Gate { get; } = new(1, 1);
}
