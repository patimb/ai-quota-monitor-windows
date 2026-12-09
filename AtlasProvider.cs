using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

// Atlas (OpenAI Dots): no documented interface and no local log found on this PC (checked 2026-12-05:
// no Dots app or data folder; ChatGPT Desktop (OpenAI.Codex package) renders Dots avatars live with its
// orbit-character WebAssembly runtime and keeps no Dots status, preset or activity in its local storage).
// So nothing is read and nothing is invented: the card says "Status unavailable". A click opens ChatGPT.
internal sealed class AtlasProvider : IQuotaProvider
{
    public const string ChatGptUrl = "https://chatgpt.com/";

    public Task<QuotaSnapshot> ReadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new QuotaSnapshot(ProviderStatus.Off,
            "Status unavailable: OpenAI Dots has no documented local interface or log on this PC"));
}
