using System.Text.Json.Nodes;
using AIQuotaMonitor.Activity;
if (args.Contains("--real"))
{
    var rs = new ActivityStore(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    var sw = System.Diagnostics.Stopwatch.StartNew(); rs.Refresh(); var first = sw.ElapsedMilliseconds; sw.Restart(); rs.Refresh();
    Console.WriteLine($"first refresh {first} ms, second {sw.ElapsedMilliseconds} ms, events {rs.Events(null, null, 500).Count}");
    foreach (var x in rs.Sessions(true).Take(25))
        Console.WriteLine($"{x.Agent,-11} {x.Status,-8} {x.Basis,-8} {x.Model,-24} {x.Project,-18} sub={x.IsSubagent} | {x.Title} | {x.CurrentActivity} | {x.LastResult}");
    return 0;
}

// Dependency-free test runner: `dotnet run --project tests/ActivityTests` (exit code 1 on failure).
var failures = 0; var count = 0;
void Check(bool ok, string name) { count++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }
var T0 = DateTimeOffset.Parse("2026-12-14T12:00:00Z");
void NoEmit(ActivityEvent _) { }

// ---- Redaction ----
string[] secrets =
{
    "Authorization: Bearer abcdef1234567890abcdef", "sk-ant-api03-ABCDEFGHIJKLMNOPQRSTUV", "ghp_abcdefghijklmnopqrstuvwxyz0123456789",
    "password=hunter2secret", "api_key: \"AbCd1234EfGh\"", "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dBjftJeZ4CVPmB92K27uhbUJU1p1r",
    "postgres://user:s3cretpass@host/db", "AKIAIOSFODNN7EXAMPLE", "csrfToken\": \"e23c109e-bed6-4bee\"",
    "-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBg\n-----END PRIVATE KEY-----", "0123456789abcdef0123456789abcdef01234567",
};
foreach (var sec in secrets)
{
    var cl0 = Redactor.Clean("avant " + sec + " après");
    Check(cl0.Contains(Redactor.Mask), "masque: " + sec[..Math.Min(20, sec.Length)]);
    foreach (var frag in new[] { "abcdef1234567890abcdef", "ABCDEFGHIJKLMNOPQRSTUV", "hunter2secret", "AbCd1234EfGh", "s3cretpass", "IOSFODNN7EXAMPLE", "MIIEvQIBADANBg", "dBjftJeZ4CVPmB92K27" })
        Check(!cl0.Contains(frag), "fuite de " + frag);
}
Check(Redactor.Clean("git commit -m fix: update parser") == "git commit -m fix: update parser", "texte normal inchangé");
Check(Redactor.Clean("session 744ba961-9625-4bf9-acd9-742ee8256919 ok").Contains("744ba961-9625"), "uuid conservé");
Check(Redactor.Line("a\n\n  b", 50) == "a b", "Line aplati");
Check(Redactor.Line(new string('x', 10) + " " + new string('y', 300), 40).Length <= 40, "Line tronqué");

// ---- Claude parser ----
var cl = new ClaudeParser("s1"); var ev = new List<ActivityEvent>();
cl.Feed("""{"type":"custom-title","customTitle":"Mon chantier"}""", ev.Add);
cl.Feed("""{"type":"user","timestamp":"2026-12-14T12:00:00Z","cwd":"D:\\AI\\prism","message":{"role":"user","content":"Fais le truc avec Bearer abcdefghijklmnop"}}""", ev.Add);
cl.Feed("""{"type":"user","timestamp":"2026-12-14T12:00:01Z","isMeta":true,"message":{"role":"user","content":"meta"}}""", ev.Add);
cl.Feed("""{"type":"user","timestamp":"2026-12-14T12:00:02Z","message":{"role":"user","content":"<system-reminder>x</system-reminder>"}}""", ev.Add);
cl.Feed("""{"type":"assistant","timestamp":"2026-12-14T12:00:05Z","message":{"model":"claude-opus-5-5","stop_reason":"tool_use","content":[{"type":"tool_use","name":"Bash","input":{"command":"git commit -m x"}}]}}""", ev.Add);
var s = cl.Snapshot(T0.AddSeconds(10), T0);
Check(s.Model == "claude-opus-5-5" && s.Project == "prism" && s.Title == "Mon chantier", "claude méta");
Check(s.LastInstruction.StartsWith("Fais le truc") && !s.LastInstruction.Contains("abcdefghijklmnop"), "claude instruction masquée");
Check(s.CurrentActivity == "Bash: git commit -m x", "claude activité");
Check(s.Status == SessionStatus.Active && s.Basis == StatusBasis.Observed, "claude actif observé");
cl.Feed("""{"type":"user","timestamp":"2026-12-14T12:00:07Z","message":{"role":"user","content":[{"type":"tool_result","content":"[main 1a2b3c4] fix: parser\n 1 file changed"}]}}""", ev.Add);
Check(cl.Snapshot(T0.AddSeconds(8), T0).LastResult == "commit 1a2b3c4 (main) fix: parser", "claude commit détecté");
Check(ev.Any(e => e.Kind == "result"), "claude événement result");
Check(cl.Snapshot(T0.AddMinutes(4), T0).Status == SessionStatus.Blocked || cl.Snapshot(T0.AddMinutes(4), T0).Status == SessionStatus.Active, "claude après résultat");
cl.Feed("""{"type":"assistant","timestamp":"2026-12-14T12:00:09Z","message":{"model":"claude-opus-5-5","stop_reason":"end_turn","content":[{"type":"text","text":"Terminé."}]}}""", ev.Add);
Check(cl.Snapshot(T0.AddSeconds(20), T0).Status == SessionStatus.Waiting, "claude en attente");
Check(cl.Snapshot(T0.AddHours(2), T0).Status == SessionStatus.Done && cl.Snapshot(T0.AddHours(2), T0).Basis == StatusBasis.Inferred, "claude terminé inféré");
cl.Feed("pas du json {", ev.Add);
// Blocked: tool pending for > 3 minutes.
var cb = new ClaudeParser("s2");
cb.Feed("""{"type":"assistant","timestamp":"2026-12-14T12:00:00Z","message":{"model":"m","stop_reason":"tool_use","content":[{"type":"tool_use","name":"Edit","input":{"file_path":"a.cs"}}]}}""", NoEmit);
Check(cb.Snapshot(T0.AddMinutes(5), T0).Status == SessionStatus.Blocked, "claude bloqué inféré");
Check(new ClaudeParser("x").Snapshot(T0, T0).Status == SessionStatus.Unknown, "claude inconnu");

// ---- Codex parser ----
var cx = new CodexParser("c1");
cx.Feed("""{"timestamp":"2026-12-14T12:00:00Z","type":"session_meta","payload":{"id":"cid","cwd":"D:\\AI\\prism-mcp-v2","source":"vscode"}}""", NoEmit);
cx.Feed("""{"timestamp":"2026-12-14T12:00:01Z","type":"turn_context","payload":{"model":"gpt-6.3-astra","cwd":"D:\\AI\\prism-mcp-v2"}}""", NoEmit);
cx.Feed("""{"timestamp":"2026-12-14T12:00:02Z","type":"event_msg","payload":{"type":"task_started"}}""", NoEmit);
cx.Feed("""{"timestamp":"2026-12-14T12:00:03Z","type":"event_msg","payload":{"type":"item_completed","item":{"type":"UserMessage","content":[{"type":"text","text":"GO PRISM token=abcd1234efgh"}]}}}""", NoEmit);
cx.Feed("""{"timestamp":"2026-12-14T12:00:04Z","type":"response_item","payload":{"type":"function_call","name":"shell","arguments":"{\"command\":\"npm test\"}"}}""", NoEmit);
var c = cx.Snapshot(T0.AddSeconds(10), T0);
Check(c.Id == "cid" && c.Model == "gpt-6.3-astra" && c.Project == "prism-mcp-v2", "codex méta");
Check(c.CurrentActivity == "shell: npm test" && c.Status == SessionStatus.Active, "codex activité");
Check(!c.LastInstruction.Contains("abcd1234efgh"), "codex instruction masquée");
cx.Feed("""{"timestamp":"2026-12-14T12:00:09Z","type":"event_msg","payload":{"type":"task_complete"}}""", NoEmit);
Check(cx.Snapshot(T0.AddSeconds(12), T0).Status == SessionStatus.Waiting, "codex en attente");
var sub = new CodexParser("g");
sub.Feed("""{"timestamp":"2026-12-14T12:00:00Z","type":"session_meta","payload":{"id":"g","source":{"subagent":{"other":"guardian"}}}}""", NoEmit);
Check(sub.Snapshot(T0, T0).IsSubagent, "codex sous-agent");

// ---- Antigravity parser ----
var ag = new AntigravityParser("a1");
ag.Feed("""{"step_index":0,"source":"USER_EXPLICIT","type":"USER_INPUT","status":"DONE","created_at":"2026-12-14T12:00:00Z","content":"<USER_REQUEST>\n# GO — Site vitrine\nDans D:\\AI\\zorveo faire x\n</USER_REQUEST>"}""", NoEmit);
ag.Feed("""{"step_index":1,"source":"MODEL","type":"PLANNER_RESPONSE","status":"DONE","created_at":"2026-12-14T12:00:05Z","model":"gemini-4-neon-medium","tool_calls":[{"name":"update_focus","args":{"focus":"\"Lecture du design\""}}]}""", NoEmit);
var a = ag.Snapshot(T0.AddSeconds(8), T0);
Check(a.Model == "gemini-4-neon-medium" && a.Project == "zorveo" && a.CurrentActivity == "Focus : Lecture du design", "antigravity méta");
Check(a.LastInstruction.StartsWith("GO — Site"), "antigravity instruction");
ag.Feed("""{"step_index":2,"source":"MODEL","type":"PLANNER_RESPONSE","status":"DONE","created_at":"2026-12-14T12:00:20Z","content":"Fini, voir https://github.com/o/r/pull/12"}""", NoEmit);
Check(ag.Snapshot(T0.AddSeconds(25), T0).Status == SessionStatus.Waiting, "antigravity en attente");

// ---- Store: incremental reading on real files ----
var home = Path.Combine(Path.GetTempPath(), "ac-test-" + Guid.NewGuid().ToString("N"));
var proj = Path.Combine(home, ".claude", "projects", "D--AI-x"); Directory.CreateDirectory(proj);
var file = Path.Combine(proj, "sess-1.jsonl");
File.WriteAllText(file, """{"type":"user","timestamp":"2026-12-14T12:00:00Z","cwd":"D:\\AI\\x","message":{"role":"user","content":"hello"}}""" + "\n");
var store = new ActivityStore(home) { Window = TimeSpan.FromDays(3650), Clock = () => T0.AddSeconds(5) };
store.Refresh();
Check(store.Sessions().Count == 1 && store.Sessions()[0].LastInstruction == "hello", "store lit");
// Partial line (no trailing newline) must wait for completion.
File.AppendAllText(file, """{"type":"assistant","timestamp":"2026-12-14T12:00:03Z","message":{"model":"m","stop_reason":"tool_use","content":[{"type":"tool_use","name":"Read","input":{"file_path":"a.txt"}}]}}""");
store.Refresh();
Check(store.Sessions()[0].CurrentActivity != "Read: a.txt", "ligne partielle ignorée");
File.AppendAllText(file, "\n");
store.Refresh();
Check(store.Sessions()[0].CurrentActivity == "Read: a.txt", "ligne complétée lue");
Check(store.Events().Count >= 2, "événements");
Check(store.Events("sess-1", null, 1).Count == 1, "filtre session");
// Two simultaneous sessions of the same agent.
File.WriteAllText(Path.Combine(proj, "sess-2.jsonl"), """{"type":"user","timestamp":"2026-12-14T12:00:01Z","cwd":"D:\\AI\\y","message":{"role":"user","content":"autre"}}""" + "\n");
store.Refresh();
Check(store.Sessions().Count(x => x.Agent == AgentKind.Claude) == 2, "plusieurs sessions par agent");

// ---- MCP ----
var mcp = new McpServer(store, new string('a', 64));
Check(mcp.Authorized("Bearer " + new string('a', 64)) && !mcp.Authorized("Bearer " + new string('b', 64)) && !mcp.Authorized(null), "auth jeton");
var list = JsonNode.Parse(mcp.HandleJson("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""")!)!;
var names = list["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToArray();
Check(names.SequenceEqual(new[] { "list_sessions", "get_session", "recent_events" }), "outils exposés");
Check(list["result"]!["tools"]!.AsArray().All(t => t!["annotations"]!["readOnlyHint"]!.GetValue<bool>()), "tous lecture seule");
var call = mcp.HandleJson("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"list_sessions","arguments":{"agent":"claude"}}}""")!;
Check(call.Contains("sess-1") && call.Contains("sess-2"), "list_sessions");
var one = mcp.HandleJson("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_session","arguments":{"id":"sess-1"}}}""")!;
Check(one.Contains("recent_events"), "get_session");
Check(mcp.HandleJson("""{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"delete_everything"}}""")!.Contains("error"), "outil inconnu refusé");
Check(mcp.HandleJson("""{"jsonrpc":"2.0","method":"notifications/initialized"}""") is null, "notification sans réponse");
File.AppendAllText(file, """{"type":"user","timestamp":"2026-12-14T12:00:09Z","message":{"role":"user","content":"utilise password=SuperSecret99 et Bearer zzzzzzzzzzzzzzzz"}}""" + "\n");
store.Refresh();
var leak = mcp.HandleJson("""{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"recent_events","arguments":{"limit":50}}}""")!;
Check(!leak.Contains("SuperSecret99") && !leak.Contains("zzzzzzzzzzzzzzzz"), "MCP sans secret");

try { Directory.Delete(home, true); } catch { }
Console.WriteLine($"{count - failures}/{count} tests OK");
return failures == 0 ? 0 : 1;
