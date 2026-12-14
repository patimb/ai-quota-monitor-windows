using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AIQuotaMonitor.Activity;

/// <summary>Discovers local agent logs and reads only the appended bytes on each refresh.</summary>
public sealed class ActivityStore
{
    private sealed class Tracked
    {
        public ISessionParser Parser = null!;
        public long Offset;
        public DateTime Written;
        public string Pending = "";
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Tracked> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ActivityEvent> events = new();
    private readonly string home;
    public TimeSpan Window { get; set; } = TimeSpan.FromHours(36);
    public int MaxFiles { get; set; } = 60;
    public int MaxEvents { get; set; } = 600;
    /// <summary>Large logs are read from their tail on first sight.</summary>
    public long InitialReadLimit { get; set; } = 6_000_000;
    public DateTimeOffset LastRefresh { get; private set; }
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.UtcNow;

    public ActivityStore(string homeDirectory) { home = homeDirectory; }

    public IEnumerable<(string Path, Func<string, ISessionParser> Make)> Discover()
    {
        var cutoff = DateTime.UtcNow - Window;
        var claude = Path.Combine(home, ".claude", "projects");
        if (Directory.Exists(claude))
            foreach (var dir in Directory.EnumerateDirectories(claude))
                foreach (var f in Safe(() => Directory.EnumerateFiles(dir, "*.jsonl")))
                    if (File.GetLastWriteTimeUtc(f) >= cutoff) yield return (f, id => new ClaudeParser(id));

        var codex = Path.Combine(home, ".codex", "sessions");
        if (Directory.Exists(codex))
            foreach (var f in Safe(() => Directory.EnumerateFiles(codex, "rollout-*.jsonl", SearchOption.AllDirectories)))
                if (File.GetLastWriteTimeUtc(f) >= cutoff) yield return (f, id => new CodexParser(id));

        foreach (var root in new[] { Path.Combine(home, ".gemini", "antigravity", "brain"), Path.Combine(home, ".gemini", "antigravity-cli", "brain") })
            if (Directory.Exists(root))
                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    var f = Path.Combine(dir, ".system_generated", "logs", "transcript.jsonl");
                    if (File.Exists(f) && File.GetLastWriteTimeUtc(f) >= cutoff) yield return (f, id => new AntigravityParser(id));
                }
    }

    private static IEnumerable<string> Safe(Func<IEnumerable<string>> list)
    {
        try { return list().ToList(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    public void Refresh()
    {
        lock (gate)
        {
            var found = Discover().OrderByDescending(d => File.GetLastWriteTimeUtc(d.Path)).Take(MaxFiles).ToList();
            foreach (var (path, make) in found)
            {
                try { Pump(path, make); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            var keep = found.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var gone in files.Keys.Where(k => !keep.Contains(k)).ToList()) files.Remove(gone);
            LastRefresh = Clock();
        }
    }

    private void Pump(string path, Func<string, ISessionParser> make)
    {
        var info = new FileInfo(path);
        if (!files.TryGetValue(path, out var t))
        {
            var id = Path.GetFileNameWithoutExtension(path);
            if (id == "transcript") id = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(path)!)!)!);
            t = files[path] = new Tracked { Parser = make(id) };
            if (info.Length > InitialReadLimit) { t.Offset = info.Length - InitialReadLimit; t.Pending = "\0skip"; }
        }
        t.Written = info.LastWriteTimeUtc;
        if (info.Length < t.Offset) { t.Offset = 0; t.Pending = ""; t.Parser = make(t.Parser.SessionId); }
        if (info.Length == t.Offset) return;

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        fs.Seek(t.Offset, SeekOrigin.Begin);
        var buffer = new byte[(int)Math.Min(info.Length - t.Offset, 16_000_000)];
        var read = fs.Read(buffer, 0, buffer.Length);
        t.Offset += read;
        var chunk = t.Pending + Encoding.UTF8.GetString(buffer, 0, read);
        var skipFirst = t.Pending == "\0skip";
        if (skipFirst) chunk = chunk[5..];
        var lastNl = chunk.LastIndexOf('\n');
        if (lastNl < 0) { t.Pending = chunk; return; }
        t.Pending = chunk[(lastNl + 1)..];
        var lines = chunk[..lastNl].Split('\n');
        for (var i = skipFirst ? 1 : 0; i < lines.Length; i++)
        {
            var l = lines[i].Trim();
            if (l.Length > 0) t.Parser.Feed(l, Push);
        }
    }

    private void Push(ActivityEvent e)
    {
        events.Add(e);
        if (events.Count > MaxEvents) events.RemoveRange(0, events.Count - MaxEvents);
    }

    public IReadOnlyList<SessionSnapshot> Sessions(bool includeSubagents = false)
    {
        lock (gate)
        {
            var now = Clock();
            return files.Values
                .Select(t => t.Parser.Snapshot(now, new DateTimeOffset(t.Written, TimeSpan.Zero)))
                .Where(s => includeSubagents || !s.IsSubagent)
                .OrderBy(s => s.Status is SessionStatus.Done or SessionStatus.Unknown ? 1 : 0)
                .ThenByDescending(s => s.LastActivityAt)
                .ToList();
        }
    }

    public IReadOnlyList<ActivityEvent> Events(string? sessionId = null, DateTimeOffset? since = null, int limit = 50)
    {
        lock (gate)
            return events.Where(e => (sessionId is null || e.SessionId == sessionId) && (since is null || e.Time > since))
                .OrderByDescending(e => e.Time).Take(Math.Clamp(limit, 1, 500)).ToList();
    }
}
