using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AIQuotaMonitor;

// Detects agent activity from local transcript writes only: no network, no CLI calls, no quota use.
internal static class ActivityMonitor
{
    private static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan RescanInterval = TimeSpan.FromSeconds(10);
    private static readonly ConcurrentDictionary<string, DateTimeOffset> LastWrite = new();
    private static readonly Dictionary<string, FileSystemWatcher> Watchers = new(StringComparer.OrdinalIgnoreCase);
    private static readonly (string Provider, string Folder)[] Targets;
    private static readonly object Gate = new();
    private static DateTimeOffset nextScan;

    static ActivityMonitor()
    {
        var home = AppPaths.Home;
        var targets = new List<(string, string)>
        {
            ("Claude Code", Path.Combine(home, ".claude", "projects")),
            ("Codex", Path.Combine(home, ".codex", "sessions"))
        };
        // Conversation folders only: Antigravity's /usage quota read writes logs, never conversations.
        foreach (var app in new[] { "antigravity", "antigravity-cli" })
            foreach (var folder in new[] { "conversations", "brain" })
                targets.Add(("Antigravity", Path.Combine(home, ".gemini", app, folder)));
        Targets = [.. targets];
    }

    private static readonly ConcurrentDictionary<string, string> LastFiles = new();

    // The file the agent wrote last: used to describe its current action, read locally.
    public static string? LastFile(string provider) => LastFiles.TryGetValue(provider, out var file) ? file : null;
    public static DateTimeOffset? LastWriteTime(string provider) =>
        LastWrite.TryGetValue(provider, out var time) ? time : null;

    public static bool IsActive(string provider)
    {
        Rescan();
        return LastWrite.TryGetValue(provider, out var time) && DateTimeOffset.UtcNow - time < ActiveWindow;
    }

    // Folders created after startup get a watcher; deleted or broken ones are dropped and retried.
    private static void Rescan()
    {
        lock (Gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (now < nextScan)
                return;
            nextScan = now + RescanInterval;

            foreach (var folder in Watchers.Keys.Where(folder => !Directory.Exists(folder)).ToArray())
                Drop(folder);
            foreach (var (provider, folder) in Targets)
                if (!Watchers.ContainsKey(folder) && Directory.Exists(folder))
                    Watch(provider, folder);
        }
    }

    private static void Watch(string provider, string folder)
    {
        // The dashboard's own Claude /usage probe must not count as activity.
        var excluded = provider == "Claude Code" && ClaudeProbe.EnsureFolder() is { Length: > 0 } probe
            ? Regex.Replace(probe, "[^A-Za-z0-9]", "-") : null;
        try
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 65536,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
            };
            void Record(object _, FileSystemEventArgs e)
            {
                if (excluded is not null &&
                    Path.GetRelativePath(folder, e.FullPath).StartsWith(excluded, StringComparison.OrdinalIgnoreCase))
                    return;
                LastWrite[provider] = DateTimeOffset.UtcNow;
                if (Path.HasExtension(e.FullPath))
                    LastFiles[provider] = e.FullPath;
            }
            watcher.Changed += Record;
            watcher.Created += Record;
            watcher.Renamed += Record;
            watcher.Error += (_, _) =>
            {
                lock (Gate)
                    Drop(folder);
            };
            watcher.EnableRaisingEvents = true;
            Watchers[folder] = watcher;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    private static void Drop(string folder)
    {
        if (!Watchers.Remove(folder, out var watcher))
            return;
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
    }
}
