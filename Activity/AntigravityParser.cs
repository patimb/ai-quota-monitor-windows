using System;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIQuotaMonitor.Activity;

/// <summary>Antigravity: ~/.gemini/antigravity/brain/&lt;conversation&gt;/.system_generated/logs/transcript.jsonl</summary>
public sealed class AntigravityParser : ParserBase
{
    private SessionStatus observed = SessionStatus.Unknown;
    private string reason = "aucun événement exploitable";
    private static readonly Regex WinPath = new(@"\b[A-Za-z]:\\[^\s""'`<>|*?]+", RegexOptions.Compiled);

    public override AgentKind Agent => AgentKind.Antigravity;
    public AntigravityParser(string sessionId) { SessionId = sessionId; }

    public override void Feed(string line, Action<ActivityEvent> emit)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(line); } catch (JsonException) { return; }
        using (doc)
        {
            var root = doc.RootElement;
            var time = Time(root, "created_at");
            Touch(time);
            var type = Str(root, "type");
            var content = Str(root, "content");
            switch (type)
            {
                case "USER_INPUT":
                    var req = Regex.Replace(content, @"</?USER_REQUEST>", "").Trim();
                    Instruction = Redactor.Line(req.TrimStart('#', ' '), 240);
                    if (Title.Length == 0) Title = Redactor.Line(req.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.TrimStart('#', ' ') ?? "", 120);
                    if (Project.Length == 0 && WinPath.Match(req) is { Success: true } m) Project = LeafName(m.Value.TrimEnd('.', ',', ')', ';'));
                    Current = "Instruction reçue"; observed = SessionStatus.Active; reason = "instruction reçue";
                    Emit(emit, time, "instruction", Instruction);
                    break;
                case "PLANNER_RESPONSE":
                    if (Str(root, "model") is { Length: > 0 } model) Model = model;
                    var calls = Prop(root, "tool_calls");
                    if (calls.ValueKind == JsonValueKind.Array && calls.GetArrayLength() > 0)
                    {
                        var call = calls.EnumerateArray().Last();
                        var name = Str(call, "name");
                        var args = Prop(call, "args");
                        Current = name == "update_focus" && Str(args, "focus") is { Length: > 0 } f
                            ? Redactor.Line("Focus : " + f.Trim('"'), 140) : Describe(name, args);
                        observed = SessionStatus.Active; reason = "appel d'outil en cours";
                        Emit(emit, time, "tool", Current);
                    }
                    else if (content.Length > 0)
                    {
                        Current = Redactor.Line("Réponse : " + content, 140);
                        observed = SessionStatus.Waiting; reason = "réponse finale sans appel d'outil";
                        Emit(emit, time, "turn-end", Current);
                    }
                    break;
                default:
                    if (content.Length > 0)
                    {
                        var before = Result; ScanResult(content);
                        if (Result != before) Emit(emit, time, "result", Result);
                    }
                    if (Str(root, "source") == "MODEL" && Str(root, "status") is { Length: > 0 } st && st != "DONE")
                    { observed = SessionStatus.Active; reason = "étape " + st; }
                    break;
            }
        }
    }

    private void Emit(Action<ActivityEvent> emit, DateTimeOffset? time, string kind, string text)
    {
        if (time is not null) emit(new ActivityEvent { Time = time.Value, SessionId = SessionId, Agent = Agent, Kind = kind, Text = text });
    }

    public override SessionSnapshot Snapshot(DateTimeOffset now, DateTimeOffset fileWrittenAt) =>
        observed == SessionStatus.Unknown
            ? Build(SessionStatus.Unknown, StatusBasis.Inferred, reason)
            : Settle(observed, reason, now, fileWrittenAt);
}
