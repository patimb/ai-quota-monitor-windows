using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AIQuotaMonitor;

// Missions assigned to each agent, edited by right-click and kept in %LOCALAPPDATA%\AI Quota Monitor\missions.json.
internal static class MissionStore
{
    public const int MaxLength = 48;

    private static readonly Dictionary<string, string> Defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Claude Code"] = "PRISM BI",
        ["Codex"] = "Synology & Backups",
        ["Antigravity"] = "HomeGuard",
        ["Hermes"] = "Incident Analysis",
        ["Atlas"] = "Research & Intelligence",
        ["Grok"] = "Unassigned"
    };

    private static string FilePath => Path.Combine(AppPaths.Data, "missions.json");
    private static Dictionary<string, string>? saved;

    public static string Default(string agent) => Defaults.TryGetValue(agent, out var mission) ? mission : "Unassigned";

    public static string Get(string agent)
    {
        saved ??= Load();
        return saved.TryGetValue(agent, out var mission) && mission.Length > 0 ? mission : Default(agent);
    }

    public static void Set(string agent, string mission)
    {
        saved ??= Load();
        mission = mission.Trim();
        if (mission.Length > MaxLength)
            mission = mission[..MaxLength];
        if (mission.Length == 0 || mission == Default(agent))
            saved.Remove(agent);
        else
            saved[agent] = mission;
        Save(saved);
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) is { } values
                ? new(values, StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void Save(Dictionary<string, string> values)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Data);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(values, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
