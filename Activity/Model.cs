using System;

namespace AIQuotaMonitor.Activity;

public enum AgentKind { Claude, Codex, Antigravity }
public enum SessionStatus { Active, Waiting, Done, Blocked, Unknown }

/// <summary>Observed: read directly from a log event. Inferred: deduced from timing or event order.</summary>
public enum StatusBasis { Observed, Inferred }

public sealed class ActivityEvent
{
    public DateTimeOffset Time { get; init; }
    public string SessionId { get; init; } = "";
    public AgentKind Agent { get; init; }
    public string Kind { get; init; } = "";
    public string Text { get; init; } = "";
}

public sealed class SessionSnapshot
{
    public AgentKind Agent { get; init; }
    public string Id { get; init; } = "";
    public string Model { get; init; } = "";
    public string Project { get; init; } = "";
    public string Title { get; init; } = "";
    public string LastInstruction { get; init; } = "";
    public string CurrentActivity { get; init; } = "";
    public SessionStatus Status { get; init; }
    public StatusBasis Basis { get; init; }
    public string StatusReason { get; init; } = "";
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? LastActivityAt { get; init; }
    public string LastResult { get; init; } = "";
    public bool IsSubagent { get; init; }
}

/// <summary>Incremental parser: one instance per log file, fed one JSON line at a time.</summary>
public interface ISessionParser
{
    AgentKind Agent { get; }
    string SessionId { get; }
    void Feed(string jsonLine, Action<ActivityEvent> emit);
    SessionSnapshot Snapshot(DateTimeOffset now, DateTimeOffset fileWrittenAt);
}
