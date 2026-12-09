using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

internal enum GuardLevel { Unavailable, Clear, Warning, Critical }

internal sealed record GuardState(GuardLevel Level, int Critical, int Other, string Summary);

// HomeGuard, read-only: GET /api/alerts?filter=active on 127.0.0.1:4789 every 15 s. Never POST, never acknowledges.
internal static class HomeGuardStatus
{
    public const string Url = "http://127.0.0.1:4789";
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    public static async Task<GuardState> ReadAsync(CancellationToken token)
    {
        if (AppPaths.Isolated)
            return new(GuardLevel.Unavailable, 0, 0, "HomeGuard: not checked in isolated mode");
        try
        {
            using var document = JsonDocument.Parse(await Http.GetStringAsync($"{Url}/api/alerts?filter=active", token));
            var alerts = document.RootElement.Get("alerts").Items()
                .Select(alert => (Severity: alert.Get("severity").Text(), Title: alert.Get("title").Text()))
                .ToArray();
            var critical = alerts.Count(alert => alert.Severity == "critical");
            var other = alerts.Length - critical;
            if (alerts.Length == 0)
                return new(GuardLevel.Clear, 0, 0, "HomeGuard: no active alert\nClick to open the dashboard");
            var lines = alerts.OrderBy(alert => alert.Severity == "critical" ? 0 : alert.Severity == "warning" ? 1 : 2)
                .Take(8).Select(alert => $"{(alert.Severity == "critical" ? "● CRITICAL" : alert.Severity == "warning" ? "● Warning" : "● Info")} · {alert.Title}");
            var more = alerts.Length > 8 ? $"\n+ {alerts.Length - 8} more" : "";
            return new(critical > 0 ? GuardLevel.Critical : GuardLevel.Warning, critical, other,
                $"HomeGuard: {critical} critical, {other} other active alert{(alerts.Length > 1 ? "s" : "")}\n" +
                string.Join("\n", lines) + more + "\nClick to open the dashboard");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
            && !token.IsCancellationRequested)
        {
            return new(GuardLevel.Unavailable, 0, 0, $"HomeGuard unavailable ({Url})\nClick to try opening the dashboard");
        }
    }
}
