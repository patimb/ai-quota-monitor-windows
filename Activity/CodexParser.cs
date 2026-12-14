using System;
using System.Linq;
using System.Text.Json;

namespace AIQuotaMonitor.Activity;

/// <summary>Codex: ~/.codex/sessions/YYYY/MM/DD/rollout-*.jsonl</summary>
public sealed class CodexParser : ParserBase
{
    private SessionStatus observed = SessionStatus.Unknown;
    private string reason = "aucun événement exploitable";
    private bool subagent;

    public override AgentKind Agent => AgentKind.Codex;
    public CodexParser(string sessionId) { SessionId = sessionId; }

    public override void Feed(string line, Action<ActivityEvent> emit)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(line); } catch (JsonException) { return; }
        using (doc)
        {
            var root = doc.RootElement;
            var time = Time(root, "timestamp");
            var p = Prop(root, "payload");
            var type = Str(root, "type");
            var ptype = Str(p, "type");
            if (type != "world_state") Touch(time);
            switch (type)
            {
                case "session_meta":
                    if (Str(p, "id") is { Length: > 0 } id) SessionId = id;
                    if (Str(p, "cwd") is { Length: > 0 } cwd) Project = LeafName(cwd);
                    subagent = Prop(p, "source").ValueKind == JsonValueKind.Object && Prop(p, "source").TryGetProperty("subagent", out _);
                    break;
                case "turn_context":
                    if (Str(p, "model") is { Length: > 0 } m) Model = m;
                    if (Str(p, "cwd") is { Length: > 0 } c) Project = LeafName(c);
                    break;
                case "event_msg": OnEvent(p, ptype, time, emit); break;
                case "response_item": OnItem(p, ptype, time, emit); break;
            }
        }
    }

    private void OnEvent(JsonElement p, string ptype, DateTimeOffset? time, Action<ActivityEvent> emit)
    {
        switch (ptype)
        {
            case "task_started": observed = SessionStatus.Active; reason = "tour en cours (task_started)"; break;
            case "task_complete":
                observed = SessionStatus.Waiting; reason = "tour terminé (task_complete)";
                Emit(emit, time, "turn-end", Current); break;
            case "turn_aborted":
                observed = SessionStatus.Waiting; reason = "tour interrompu (turn_aborted)";
                Emit(emit, time, "turn-end", "interrompu"); break;
            case "item_completed":
                var item = Prop(p, "item");
                var it = Str(item, "type");
                if (it == "UserMessage")
                {
                    var text = string.Concat(Prop(item, "content").ValueKind == JsonValueKind.Array
                        ? Prop(item, "content").EnumerateArray().Select(c => Str(c, "text")) : Array.Empty<string>());
                    if (text.Length > 0 && !text.TrimStart().StartsWith('<') && !text.StartsWith("# AGENTS.md"))
                    {
                        Instruction = Redactor.Line(text, 240);
                        Current = "Instruction reçue";
                        Emit(emit, time, "instruction", Instruction);
                    }
                }
                else if (it == "AgentMessage" && Str(item, "text") is { Length: > 0 } t)
                    Current = Redactor.Line("Message : " + t, 140);
                break;
        }
    }

    private void OnItem(JsonElement p, string ptype, DateTimeOffset? time, Action<ActivityEvent> emit)
    {
        switch (ptype)
        {
            case "function_call":
            case "custom_tool_call":
                JsonElement args = default;
                var raw = Str(p, ptype == "function_call" ? "arguments" : "input");
                if (ptype == "function_call")
                    try { using var d = JsonDocument.Parse(raw); args = d.RootElement.Clone(); } catch (JsonException) { }
                Current = args.ValueKind == JsonValueKind.Object ? Describe(Str(p, "name"), args)
                    : Redactor.Line(Str(p, "name") + ": " + raw, 140);
                Emit(emit, time, "tool", Current);
                break;
            case "function_call_output":
            case "custom_tool_call_output":
                var output = Prop(p, "output");
                var text = output.ValueKind == JsonValueKind.String ? output.GetString()
                    : output.ValueKind == JsonValueKind.Array ? string.Concat(output.EnumerateArray().Select(o => Str(o, "text"))) : "";
                var before = Result;
                ScanResult(text);
                if (Result != before) Emit(emit, time, "result", Result);
                break;
        }
    }

    private void Emit(Action<ActivityEvent> emit, DateTimeOffset? time, string kind, string text)
    {
        if (time is not null) emit(new ActivityEvent { Time = time.Value, SessionId = SessionId, Agent = Agent, Kind = kind, Text = text });
    }

    public override SessionSnapshot Snapshot(DateTimeOffset now, DateTimeOffset fileWrittenAt) =>
        observed == SessionStatus.Unknown
            ? Build(SessionStatus.Unknown, StatusBasis.Inferred, reason, subagent)
            : Settle(observed, reason, now, fileWrittenAt, subagent);
}
