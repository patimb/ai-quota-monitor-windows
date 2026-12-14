using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor.Activity;

/// <summary>
/// Read-only MCP endpoint (JSON-RPC 2.0 over HTTP POST /mcp). Loopback only, bearer token required.
/// Nothing is reachable from outside the machine unless the user tunnels the port on purpose.
/// </summary>
public sealed class McpServer : IDisposable
{
    private readonly ActivityStore store;
    private readonly string token;
    private HttpListener? listener;
    private readonly CancellationTokenSource stop = new();
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public int Port { get; private set; }

    public McpServer(ActivityStore store, string token) { this.store = store; this.token = token; }

    public static string LoadOrCreateToken(string file)
    {
        if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: >= 32 } existing) return existing;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var t = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        File.WriteAllText(file, t);
        return t;
    }

    public bool Start(int port)
    {
        try
        {
            listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            Port = port;
            _ = Task.Run(Loop);
            return true;
        }
        catch (Exception e) when (e is HttpListenerException or InvalidOperationException) { listener = null; return false; }
    }

    private async Task Loop()
    {
        while (!stop.IsCancellationRequested && listener is { IsListening: true })
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); } catch { return; }
            try { Handle(ctx); } catch { try { ctx.Response.Abort(); } catch { } }
        }
    }

    public bool Authorized(string? header)
    {
        if (header is null || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        var given = Encoding.UTF8.GetBytes(header[7..].Trim());
        var expected = Encoding.UTF8.GetBytes(token);
        return given.Length == expected.Length && CryptographicOperations.FixedTimeEquals(given, expected);
    }

    private void Handle(HttpListenerContext ctx)
    {
        var req = ctx.Request; var res = ctx.Response;
        // DNS-rebinding guard: only a loopback Host and no foreign browser Origin.
        var hostOk = req.Url?.Host is "127.0.0.1" or "localhost";
        var origin = req.Headers["Origin"];
        if (!hostOk || (origin is not null && !origin.StartsWith("http://127.0.0.1") && !origin.StartsWith("http://localhost")))
        { Reply(res, 403, "{\"error\":\"forbidden\"}"); return; }
        if (!Authorized(req.Headers["Authorization"])) { res.AddHeader("WWW-Authenticate", "Bearer"); Reply(res, 401, "{\"error\":\"unauthorized\"}"); return; }
        if (req.Url!.AbsolutePath != "/mcp") { Reply(res, 404, "{\"error\":\"not found\"}"); return; }
        if (req.HttpMethod != "POST") { Reply(res, 405, "{\"error\":\"POST only\"}"); return; }
        if (req.ContentLength64 > 100_000) { Reply(res, 413, "{\"error\":\"too large\"}"); return; }
        string body;
        using (var r = new StreamReader(req.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
        var reply = HandleJson(body);
        if (reply is null) Reply(res, 202, ""); else Reply(res, 200, reply);
    }

    /// <summary>Pure JSON-RPC handler (also used by tests). Returns null for notifications.</summary>
    public string? HandleJson(string body)
    {
        JsonNode? msg;
        try { msg = JsonNode.Parse(body); } catch (JsonException) { return Error(null, -32700, "parse error"); }
        if (msg is not JsonObject o) return Error(null, -32600, "invalid request");
        var id = o["id"]?.DeepClone();
        var method = o["method"]?.GetValue<string>() ?? "";
        if (id is null) return null;
        try
        {
            JsonNode result = method switch
            {
                "initialize" => new JsonObject
                {
                    ["protocolVersion"] = o["params"]?["protocolVersion"]?.GetValue<string>() ?? "2025-06-18",
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "ai-control-center-live-activity", ["version"] = "1.0.0" },
                    ["instructions"] = "Lecture seule : sessions des agents Codex, Claude Code et Antigravity sur ce poste. Secrets masqués. Les statuts 'inferred' sont déduits des délais, pas observés.",
                },
                "ping" => new JsonObject(),
                "tools/list" => ToolList(),
                "tools/call" => CallTool(o["params"] as JsonObject),
                _ => throw new MethodAccessException(method),
            };
            return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString(Relaxed);
        }
        catch (MethodAccessException) { return Error(id, -32601, "method not found"); }
        catch (ArgumentException e) { return Error(id, -32602, e.Message); }
    }

    private static string Error(JsonNode? id, int code, string message) =>
        new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString();

    private static JsonObject Tool(string name, string description, JsonObject props, params string[] required) => new()
    {
        ["name"] = name, ["description"] = description,
        ["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray()) },
        ["annotations"] = new JsonObject { ["readOnlyHint"] = true, ["destructiveHint"] = false, ["openWorldHint"] = false },
    };

    private static JsonObject ToolList() => new()
    {
        ["tools"] = new JsonArray
        {
            Tool("list_sessions", "Liste les sessions d'agents (Codex, Claude Code, Antigravity) avec statut, activité et dernier résultat.",
                new JsonObject
                {
                    ["agent"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("claude", "codex", "antigravity") },
                    ["status"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("active", "waiting", "done", "blocked", "unknown") },
                    ["limit"] = new JsonObject { ["type"] = "integer" },
                }),
            Tool("get_session", "Détail d'une session et ses derniers événements.",
                new JsonObject { ["id"] = new JsonObject { ["type"] = "string" } }, "id"),
            Tool("recent_events", "Derniers événements (instructions, outils, résultats), tous agents ou une session.",
                new JsonObject
                {
                    ["session_id"] = new JsonObject { ["type"] = "string" },
                    ["since"] = new JsonObject { ["type"] = "string", ["description"] = "ISO 8601" },
                    ["limit"] = new JsonObject { ["type"] = "integer" },
                }),
        },
    };

    public static JsonObject ToJson(SessionSnapshot s, DateTimeOffset now) => new()
    {
        ["id"] = s.Id, ["agent"] = s.Agent.ToString().ToLowerInvariant(), ["model"] = s.Model, ["project"] = s.Project,
        ["conversation"] = s.Title, ["last_instruction"] = s.LastInstruction, ["current_activity"] = s.CurrentActivity,
        ["status"] = s.Status.ToString().ToLowerInvariant(), ["status_basis"] = s.Basis.ToString().ToLowerInvariant(),
        ["status_reason"] = s.StatusReason, ["started_at"] = s.StartedAt?.ToString("o"), ["last_activity_at"] = s.LastActivityAt?.ToString("o"),
        ["elapsed_seconds"] = s.StartedAt is null ? null : (long)(now - s.StartedAt.Value).TotalSeconds,
        ["idle_seconds"] = s.LastActivityAt is null ? null : (long)(now - s.LastActivityAt.Value).TotalSeconds,
        ["last_result"] = s.LastResult,
    };

    private static JsonObject ToJson(ActivityEvent e) => new()
    {
        ["time"] = e.Time.ToString("o"), ["session_id"] = e.SessionId, ["agent"] = e.Agent.ToString().ToLowerInvariant(),
        ["kind"] = e.Kind, ["text"] = e.Text,
    };

    private JsonObject CallTool(JsonObject? p)
    {
        var name = p?["name"]?.GetValue<string>() ?? throw new ArgumentException("missing tool name");
        var a = p["arguments"] as JsonObject ?? new JsonObject();
        var now = store.Clock();
        JsonNode payload;
        switch (name)
        {
            case "list_sessions":
                var list = store.Sessions().AsEnumerable();
                if (a["agent"]?.GetValue<string>() is { } ag) list = list.Where(s => s.Agent.ToString().Equals(ag, StringComparison.OrdinalIgnoreCase));
                if (a["status"]?.GetValue<string>() is { } st) list = list.Where(s => s.Status.ToString().Equals(st, StringComparison.OrdinalIgnoreCase));
                var limit = Math.Clamp(a["limit"]?.GetValue<int>() ?? 50, 1, 200);
                payload = new JsonObject
                {
                    ["generated_at"] = now.ToString("o"),
                    ["sessions"] = new JsonArray(list.Take(limit).Select(s => (JsonNode)ToJson(s, now)).ToArray()),
                };
                break;
            case "get_session":
                var id = a["id"]?.GetValue<string>() ?? throw new ArgumentException("id required");
                var s1 = store.Sessions(true).FirstOrDefault(s => s.Id == id) ?? throw new ArgumentException("unknown session");
                var obj = ToJson(s1, now);
                obj["recent_events"] = new JsonArray(store.Events(id, null, 30).Select(e => (JsonNode)ToJson(e)).ToArray());
                payload = obj;
                break;
            case "recent_events":
                DateTimeOffset? since = a["since"]?.GetValue<string>() is { } sv && DateTimeOffset.TryParse(sv, out var d) ? d : null;
                payload = new JsonObject
                {
                    ["events"] = new JsonArray(store.Events(a["session_id"]?.GetValue<string>(), since, a["limit"]?.GetValue<int>() ?? 50)
                        .Select(e => (JsonNode)ToJson(e)).ToArray()),
                };
                break;
            default: throw new ArgumentException("unknown tool " + name);
        }
        // Defence in depth: everything leaving the process is masked once more.
        var text = Redactor.Clean(payload.ToJsonString(new JsonSerializerOptions { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        return new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = false };
    }

    private static void Reply(HttpListenerResponse res, int code, string json)
    {
        res.StatusCode = code; res.ContentType = "application/json; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(json);
        res.ContentLength64 = bytes.Length;
        res.OutputStream.Write(bytes, 0, bytes.Length);
        res.Close();
    }

    public void Dispose() { stop.Cancel(); try { listener?.Stop(); listener?.Close(); } catch { } }
}
