using System;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIQuotaMonitor.Activity;

public abstract class ParserBase : ISessionParser
{
    // Inferred thresholds. Logs carry no explicit "finished" marker, so these are stated in the UI as inferred.
    public static readonly TimeSpan FreshWindow = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan BlockedAfter = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan DoneAfter = TimeSpan.FromMinutes(30);

    public abstract AgentKind Agent { get; }
    public string SessionId { get; protected set; } = "";
    public abstract void Feed(string jsonLine, Action<ActivityEvent> emit);
    public abstract SessionSnapshot Snapshot(DateTimeOffset now, DateTimeOffset fileWrittenAt);

    protected string Model = "", Project = "", Title = "", Instruction = "", Current = "", Result = "";
    protected DateTimeOffset? Started, Last;

    private static readonly Regex Commit = new(@"\[([\w./\-]+)(?: \(root-commit\))? ([0-9a-f]{7,40})\] (.{1,120})", RegexOptions.Compiled);
    private static readonly Regex PullRequest = new(@"https://github\.com/[\w.\-]+/[\w.\-]+/(?:pull|commit)/[\w]+", RegexOptions.Compiled);

    /// <summary>Records the latest git commit or GitHub PR/commit link seen in tool output.</summary>
    protected void ScanResult(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 400_000) return;
        var m = Commit.Match(text);
        if (m.Success) Result = Redactor.Line($"commit {m.Groups[2].Value[..7]} ({m.Groups[1].Value}) {m.Groups[3].Value}", 160);
        var p = PullRequest.Match(text);
        if (p.Success) Result = Redactor.Line(p.Value, 160);
    }

    protected void Touch(DateTimeOffset? t)
    {
        if (t is null) return;
        Started ??= t;
        if (Last is null || t > Last) Last = t;
    }

    protected static DateTimeOffset? Time(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String &&
        DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    protected static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    protected static JsonElement Prop(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) ? v : default;

    protected static string LeafName(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var i = Math.Max(trimmed.LastIndexOf('\\'), trimmed.LastIndexOf('/'));
        return i >= 0 ? trimmed[(i + 1)..] : trimmed;
    }

    /// <summary>Compact "tool: argument" label for the activity line.</summary>
    protected static string Describe(string tool, JsonElement input)
    {
        string arg = "";
        if (input.ValueKind == JsonValueKind.Object)
            foreach (var key in new[] { "command", "cmd", "file_path", "path", "pattern", "query", "url", "description", "prompt" })
                if (Str(input, key) is { Length: > 0 } s) { arg = s; break; }
        return Redactor.Line(arg.Length > 0 ? $"{tool}: {arg}" : tool, 140);
    }

    protected SessionSnapshot Build(SessionStatus status, StatusBasis basis, string reason, bool sub = false) => new()
    {
        Agent = Agent, Id = SessionId, Model = Model, Project = Project,
        Title = Title.Length > 0 ? Title : Redactor.Line(Instruction.TrimStart('#', ' ', '*'), 80), LastInstruction = Instruction,
        CurrentActivity = Current, Status = status, Basis = basis, StatusReason = reason,
        StartedAt = Started, LastActivityAt = Last, LastResult = Result, IsSubagent = sub,
    };

    /// <summary>Shared idle rules applied when the log's last event does not settle the status.</summary>
    protected SessionSnapshot Settle(SessionStatus observed, string reason, DateTimeOffset now, DateTimeOffset fileWrittenAt, bool sub = false)
    {
        var idle = now - (Last ?? fileWrittenAt);
        if (idle > DoneAfter) return Build(SessionStatus.Done, StatusBasis.Inferred, $"aucune activité depuis {(int)idle.TotalMinutes} min", sub);
        if (observed == SessionStatus.Active && idle > BlockedAfter)
            return Build(SessionStatus.Blocked, StatusBasis.Inferred, "outil lancé sans résultat depuis " + (int)idle.TotalMinutes + " min (permission ou attente possible)", sub);
        if (observed == SessionStatus.Active && idle > FreshWindow)
            return Build(SessionStatus.Active, StatusBasis.Inferred, "étape en cours, sans événement récent", sub);
        return Build(observed, StatusBasis.Observed, reason, sub);
    }
}
