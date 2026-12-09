using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

internal enum MediaAvailability { Unknown, Available, KodiOffline, Unavailable }
internal sealed record MediaState(MediaAvailability Availability, string? Version = null, DateTimeOffset? ObservedAt = null)
{
    public string Label => Availability switch
    {
        MediaAvailability.Available => "Disponible",
        MediaAvailability.KodiOffline => "Kodi hors ligne",
        MediaAvailability.Unavailable => "Serveur indisponible",
        _ => "État inconnu"
    };
}

internal static class PrismMediaStatus
{
    internal const string Url = "http://127.0.0.1:8765";
    private const string TaskName = "PRISM Media";
    private static readonly HttpClient Http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 64 * 1024 };

    public static async Task<MediaState> ReadAsync(CancellationToken token)
    {
        if (AppPaths.Isolated) return new(MediaAvailability.Unknown);
        try
        {
            using var response = await Http.GetAsync(Url + "/api/health", token);
            return response.IsSuccessStatusCode
                ? Parse(await response.Content.ReadAsStringAsync(token), DateTimeOffset.UtcNow)
                : new(MediaAvailability.Unavailable, ObservedAt: DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !token.IsCancellationRequested)
        {
            return new(MediaAvailability.Unavailable, ObservedAt: DateTimeOffset.UtcNow);
        }
    }

    internal static MediaState Parse(string payload, DateTimeOffset at)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new(MediaAvailability.Unknown, ObservedAt: at);
            var version = root.Get("version").Text();
            return root.Get("ok").ValueKind switch
            {
                JsonValueKind.False => new(MediaAvailability.Unavailable, version, at),
                JsonValueKind.True => root.Get("kodi_connected").ValueKind switch
                {
                    JsonValueKind.True => new(MediaAvailability.Available, version, at),
                    JsonValueKind.False => new(MediaAvailability.KodiOffline, version, at),
                    _ => new(MediaAvailability.Unknown, version, at)
                },
                _ => new(MediaAvailability.Unknown, version, at)
            };
        }
        catch (JsonException) { return new(MediaAvailability.Unknown, ObservedAt: at); }
    }

    public static bool OpenRemote()
    {
        var start = new ProcessStartInfo("msedge.exe") { UseShellExecute = true, Arguments = "--app=" + Url };
        try
        {
            using var process = Process.Start(start);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    // Interactive, fixed-name task only. The server and Task Scheduler retain ownership of supervision.
    public static Task<string?> StartServerAsync() => Task.Run(() =>
    {
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type is null) return "Planificateur Windows indisponible.";
            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            dynamic folder = service.GetFolder(@"\");
            dynamic task = folder.GetTask(TaskName);
            if ((int)task.State is 2 or 4) return null;
            _ = task.Run(null);
            return null;
        }
        catch (System.Runtime.InteropServices.COMException) { return "La tâche PRISM Media est absente, désactivée ou inaccessible."; }
    });
}
