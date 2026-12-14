using System;
using System.Linq;
using System.Text.Json;

namespace AIQuotaMonitor.Activity;

/// <summary>Claude Code: ~/.claude/projects/&lt;project&gt;/&lt;session&gt;.jsonl</summary>
public sealed class ClaudeParser : ParserBase
{
    private enum Tail { None, Prompt, ToolPending, ToolResult, Assistant, EndTurn }
    private Tail tail = Tail.None;
    private bool lastToolFailed;

    public override AgentKind Agent => AgentKind.Claude;
    public ClaudeParser(string sessionId) { SessionId = sessionId; }

    public override void Feed(string line, Action<ActivityEvent> emit)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(line); } catch (JsonException) { return; }
        using (doc)
        {
            var root = doc.RootElement;
            var type = Str(root, "type");
            var time = Time(root, "timestamp");
            if (Str(root, "cwd") is { Length: > 0 } cwd) Project = LeafName(cwd);
            switch (type)
            {
                case "custom-title": Title = Redactor.Line(Str(root, "customTitle"), 120); return;
                case "agent-name": if (Title.Length == 0) Title = Redactor.Line(Str(root, "agentName"), 120); return;
                case "user" when !(Prop(root, "isMeta").ValueKind == JsonValueKind.True):
                    Touch(time); OnUser(root, time, emit); return;
                case "assistant":
                    Touch(time); OnAssistant(root, time, emit); return;
            }
        }
    }

    private void OnUser(JsonElement root, DateTimeOffset? time, Action<ActivityEvent> emit)
    {
        var content = Prop(Prop(root, "message"), "content");
        if (content.ValueKind == JsonValueKind.String) { Prompt(content.GetString() ?? "", time, emit); return; }
        if (content.ValueKind != JsonValueKind.Array) return;
        foreach (var item in content.EnumerateArray())
        {
            switch (Str(item, "type"))
            {
                case "tool_result":
                    tail = Tail.ToolResult;
                    lastToolFailed = Prop(item, "is_error").ValueKind == JsonValueKind.True;
                    var body = Prop(item, "content");
                    var text = body.ValueKind == JsonValueKind.String ? body.GetString() :
                        body.ValueKind == JsonValueKind.Array ? string.Concat(System.Linq.Enumerable.Select(body.EnumerateArray(), b => Str(b, "text"))) : "";
                    var before = Result;
                    ScanResult(text);
                    if (Result != before && time is not null)
                        emit(new ActivityEvent { Time = time.Value, SessionId = SessionId, Agent = Agent, Kind = "result", Text = Result });
                    break;
                case "text": Prompt(Str(item, "text"), time, emit); break;
            }
        }
    }

    private void Prompt(string text, DateTimeOffset? time, Action<ActivityEvent> emit)
    {
        // Harness-injected blocks (reminders, command wrappers) are not instructions given by the user.
        if (text.Length == 0 || text.TrimStart().StartsWith('<')) return;
        Instruction = Redactor.Line(text, 240);
        tail = Tail.Prompt; Current = "Instruction reçue";
        if (time is not null) emit(new ActivityEvent { Time = time.Value, SessionId = SessionId, Agent = Agent, Kind = "instruction", Text = Instruction });
    }

    private void OnAssistant(JsonElement root, DateTimeOffset? time, Action<ActivityEvent> emit)
    {
        var msg = Prop(root, "message");
        if (Str(msg, "model") is { Length: > 0 } m && m != "<synthetic>") Model = m;
        var stop = Str(msg, "stop_reason");
        var content = Prop(msg, "content");
        if (content.ValueKind == JsonValueKind.Array)
            foreach (var item in content.EnumerateArray())
            {
                var t = Str(item, "type");
                if (t == "tool_use")
                {
                    Current = Describe(Str(item, "name"), Prop(item, "input"));
                    tail = Tail.ToolPending;
                    if (time is not null) emit(new ActivityEvent { Time = time.Value, SessionId = SessionId, Agent = Agent, Kind = "tool", Text = Current });
                }
                else if (t == "text" && Str(item, "text") is { Length: > 0 } txt)
                {
                    Current = Redactor.Line("Réponse : " + txt, 140);
                    tail = Tail.Assistant;
                }
            }
        if (stop == "end_turn")
        {
            tail = Tail.EndTurn;
            if (time is not null) emit(new ActivityEvent { Time = time.Value, SessionId = SessionId, Agent = Agent, Kind = "turn-end", Text = Current });
        }
    }

    public override SessionSnapshot Snapshot(DateTimeOffset now, DateTimeOffset fileWrittenAt)
    {
        return tail switch
        {
            Tail.EndTurn => Settle(SessionStatus.Waiting, "tour terminé, en attente de l'utilisateur", now, fileWrittenAt),
            Tail.ToolResult when lastToolFailed => Settle(SessionStatus.Active, "dernier outil en erreur, l'agent poursuit", now, fileWrittenAt),
            Tail.None => Build(SessionStatus.Unknown, StatusBasis.Inferred, "aucun événement exploitable"),
            _ => Settle(SessionStatus.Active, "échange en cours", now, fileWrittenAt),
        };
    }
}
