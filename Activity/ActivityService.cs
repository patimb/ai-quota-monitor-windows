using System;
using System.IO;
using System.Threading;

namespace AIQuotaMonitor.Activity;

/// <summary>Owns the store (refreshed every 5 s) and the loopback MCP endpoint for the app's lifetime.</summary>
public static class ActivityService
{
    public const int McpPort = 47813;
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private static Timer? timer;
    private static McpServer? server;
    private static int busy;

    public static ActivityStore Store { get; } = new(AppPaths.Home);
    public static string? Token { get; private set; }
    public static bool McpListening { get; private set; }
    public static string TokenFile => Path.Combine(AppPaths.Data, "activity-mcp-token.txt");
    public static event Action? Refreshed;

    public static void Start(bool mcp)
    {
        if (timer is not null) return;
        timer = new Timer(_ => Tick(), null, TimeSpan.Zero, Interval);
        if (!mcp) return;
        try
        {
            Token = McpServer.LoadOrCreateToken(TokenFile);
            server = new McpServer(Store, Token);
            McpListening = server.Start(McpPort);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { McpListening = false; }
    }

    private static void Tick()
    {
        if (Interlocked.Exchange(ref busy, 1) == 1) return;
        try { Store.Refresh(); Refreshed?.Invoke(); }
        catch (Exception) { /* a log being rewritten must never take the app down */ }
        finally { Interlocked.Exchange(ref busy, 0); }
    }

    public static void Stop() { timer?.Dispose(); timer = null; server?.Dispose(); server = null; McpListening = false; }
}
