using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

// Real Hermes state, read-only: one local GET of Hermès Control's /api/state. No POST, no LLM call, no quota.
internal sealed record AgentRuntime(bool Connected, bool Running, int Active, int Done, int Failed, int Unknown,
    string Control, string? Current = null, HermesOverview? Overview = null);

internal sealed class HermesProvider : IQuotaProvider
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);
    private const string DefaultUrl = "http://127.0.0.1:18700";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    // Mocks: the isolated preview reaches Control only when AI_QUOTA_MONITOR_HERMES_URL is set.
    private static string? BaseUrl =>
        Environment.GetEnvironmentVariable("AI_QUOTA_MONITOR_HERMES_URL") is { Length: > 0 } url ? url.TrimEnd('/')
        : AppPaths.Isolated ? null : DefaultUrl;

    public async Task<QuotaSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        if (BaseUrl is not { } url)
            return Offline("Hermès Control is not reachable in isolated mode");

        string body;
        try
        {
            body = await Http.GetStringAsync($"{url}/api/state", cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return Offline("Hermès Control is not running (127.0.0.1:18700)");
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return Parse(document.RootElement);
        }
        catch (JsonException)
        {
            return QuotaSnapshot.Unavailable("Hermès Control returned an unreadable state");
        }
    }

    private static QuotaSnapshot Offline(string detail) =>
        new(ProviderStatus.Off, detail, Runtime: new(false, false, 0, 0, 0, 0, "Control offline"));

    private static QuotaSnapshot Parse(JsonElement root)
    {
        var runtime = root.Get("runtime");
        var agentRows = root.Get("agents");
        var missionRows = root.Get("missions");
        if (runtime.ValueKind != JsonValueKind.Object || agentRows.ValueKind != JsonValueKind.Array ||
            missionRows.ValueKind != JsonValueKind.Array)
            return QuotaSnapshot.Unavailable("Hermès Control returned an invalid state");
        var connected = runtime.Get("connected").ValueKind == JsonValueKind.True;
        var model = runtime.Get("allowedModels").Items().Select(item => item.Get("id").Text())
            .FirstOrDefault(id => id.Length > 0);
        var app = root.Get("application");
        var control = $"{(app.Get("name").Text() is { Length: > 0 } name ? name : "Hermès Control")} " +
            app.Get("version").Text();

        int done = 0, failed = 0, unknown = 0, active = 0;
        string? current = null;
        foreach (var agent in agentRows.Items())
            switch (agent.Get("state").Text())
            {
                case "completed": done++; break;
                case "failed": failed++; break;
                case "unknown": unknown++; break;
                case "running" or "submitting":
                    active++;
                    current ??= agent.Get("name").Text() is { Length: > 0 } agentName ? $"Running · {agentName}" : null;
                    break;
            }
        var missionRunning = missionRows.Items()
            .Any(mission => mission.Get("state").Text() is "running" or "queued");
        var running = connected && (active > 0 || missionRunning);

        var detail = connected
            ? $"{control.Trim()} · runtime connected · {(running ? "execution in progress" : "no execution in progress")}"
            : $"{control.Trim()} · Hermes runtime disconnected";
        var overview = new HermesOverview(DateTimeOffset.UtcNow, app.Get("version").Text(), connected,
            runtime.Get("policy").Get("mode").Text(),
            agentRows.Items().Select((a, i) => Entry(a, $"Agent {i + 1}")).ToArray(),
            missionRows.Items().Select((m, i) => Entry(m, $"Mission {i + 1}")).ToArray());
        return new(connected ? ProviderStatus.Live : ProviderStatus.Off, detail,
            ModelLabel: model is null ? null : PrettyModel(model),
            Runtime: new(connected, running, Math.Max(active, running ? 1 : 0), done, failed, unknown,
                control.Trim() + (connected ? " · connected" : " · runtime off"),
                current ?? (missionRunning ? "Running · pipeline mission" : null), overview));
    }

    private static HermesEntry Entry(JsonElement value, string fallback)
    {
        var name = value.Get("name").Text();
        return new(name.Length > 0 ? name : fallback, value.Get("state").Text(),
            value.Get("result").ValueKind == JsonValueKind.String ||
            value.Get("observation").Get("result").ValueKind == JsonValueKind.String);
    }

    // "nvidia/nemotron-3.5-lightning-30b-a3b" -> "Nemotron 3.5 Lightning 30B-A3B".
    internal static string PrettyModel(string id)
    {
        var tokens = id[(id.LastIndexOf('/') + 1)..].Split('-', StringSplitOptions.RemoveEmptyEntries);
        var text = "";
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var mixed = token.Any(char.IsDigit) && token.Any(char.IsLetter);
            var previousMixed = i > 0 && tokens[i - 1].Any(char.IsDigit) && tokens[i - 1].Any(char.IsLetter);
            var word = mixed ? token.ToUpperInvariant()
                : token.Any(char.IsLetter) ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(token) : token;
            text += i == 0 ? word : (mixed && previousMixed ? "-" : " ") + word;
        }
        return text;
    }
}
