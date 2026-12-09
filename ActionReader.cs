using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AIQuotaMonitor;

// Describes what an agent is really doing from the tail of the transcript it wrote last.
// Local read only (64 KB tail, shared read): no network, no CLI, no model call, no quota.
internal static class ActionReader
{
    private const int TailBytes = 64 * 1024;

    public static string? Describe(string provider, string? file)
    {
        if (file is null || !file.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
            return null;
        string[] lines;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var start = Math.Max(0, stream.Length - TailBytes);
            stream.Seek(start, SeekOrigin.Begin);
            var buffer = new byte[stream.Length - start];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            lines = Encoding.UTF8.GetString(buffer, 0, read).Split('\n');
            if (start > 0)
                lines = lines[1..]; // first line is usually cut
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        for (var i = lines.Length - 1; i >= 0; i--)
        {
            if (lines[i].Length < 2)
                continue;
            try
            {
                using var document = JsonDocument.Parse(lines[i]);
                var text = provider == "Codex" ? Codex(document.RootElement) : Claude(document.RootElement);
                if (text is not null)
                    return text;
            }
            catch (JsonException) { }
        }
        return null;
    }

    // Claude Code: last assistant entry; tool_use -> "Tool · target", otherwise thinking or writing.
    private static string? Claude(JsonElement entry)
    {
        if (entry.Get("type").Text() != "assistant")
            return null;
        var content = entry.Get("message").Get("content").Items().ToArray();
        if (content.LastOrDefault(item => item.Get("type").Text() == "tool_use") is { ValueKind: JsonValueKind.Object } tool)
            return Tool(tool.Get("name").Text(), tool.Get("input"));
        if (content.Any(item => item.Get("type").Text() == "text"))
            return "Writing a reply";
        if (content.Any(item => item.Get("type").Text() == "thinking"))
            return "Thinking";
        return null;
    }

    // Codex: response items (tool calls, reasoning, assistant messages) and turn events.
    private static string? Codex(JsonElement entry)
    {
        var payload = entry.Get("payload");
        var kind = payload.Get("type").Text();
        switch (entry.Get("type").Text())
        {
            case "response_item":
                switch (kind)
                {
                    case "function_call":
                    {
                        JsonElement arguments = default;
                        try
                        {
                            arguments = JsonDocument.Parse(payload.Get("arguments").Text() is { Length: > 0 } a ? a : "{}")
                                .RootElement.Clone();
                        }
                        catch (JsonException) { }
                        return Tool(payload.Get("name").Text(), arguments);
                    }
                    case "custom_tool_call":
                        return Tool(payload.Get("name").Text(), default);
                    case "local_shell_call":
                        return Tool("shell", payload.Get("action"));
                    case "reasoning":
                        return "Thinking";
                    case "message" when payload.Get("role").Text() == "assistant":
                        return "Writing a reply";
                }
                return null;
            case "event_msg":
                return kind switch
                {
                    "task_started" => "Starting a task",
                    "task_complete" => "Task finished",
                    _ => null
                };
            default:
                return null;
        }
    }

    private static string Tool(string name, JsonElement input)
    {
        var target = input.Get("description").Text() is { Length: > 0 } description ? description
            : input.Get("file_path").Text() is { Length: > 0 } path ? Path.GetFileName(path)
            : input.Get("path").Text() is { Length: > 0 } other ? Path.GetFileName(other)
            : input.Get("pattern").Text() is { Length: > 0 } pattern ? pattern
            : input.Get("url").Text() is { Length: > 0 } url ? url
            : input.Get("cmd").Text() is { Length: > 0 } cmd ? cmd
            : input.Get("command") is { ValueKind: JsonValueKind.Array } parts ? parts.Items().Select(p => p.Text()).LastOrDefault() ?? ""
            : input.Get("command").Text();
        target = target.ReplaceLineEndings(" ").Trim();
        if (target.Length > 60)
            target = target[..60] + "…";
        name = name.Length == 0 ? "Tool" : name;
        return target.Length == 0 ? name : $"{name} · {target}";
    }
}
