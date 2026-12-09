using System;
using System.IO;

namespace AIQuotaMonitor;

internal static class AppPaths
{
    public static bool Candidate { get; set; }
    // Optional overrides keep tests isolated from the real profile and installed providers.
    public static string Data => Override("AI_QUOTA_MONITOR_DATA") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Candidate ? "AI Quota Monitor Candidate" : "AI Quota Monitor");

    public static string Home => Override("AI_QUOTA_MONITOR_HOME") ??
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // Mocks only: skips Windows package and loopback discovery so no real provider is reached.
    public static bool Isolated => Environment.GetEnvironmentVariable("AI_QUOTA_MONITOR_ISOLATED") == "1";

    // A set variable wins: an existing absolute path is used, anything else means "not installed".
    public static bool TryCliOverride(string variable, out string? path)
    {
        var value = Override(variable);
        path = value is not null && Path.IsPathFullyQualified(value) && File.Exists(value) ? value : null;
        return value is not null;
    }

    private static string? Override(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value.Trim('"') : null;
}

internal static class ClaudeProbe
{
    private static string ConfigFile => Path.Combine(AppPaths.Data, "claude-probe-path.txt");

    // Creates a dedicated empty folder once. Trusting it stays Claude Code's own prompt.
    public static string? EnsureFolder()
    {
        try
        {
            if (File.Exists(ConfigFile))
                return File.ReadAllText(ConfigFile).Trim();

            var folder = Directory.CreateDirectory(Path.Combine(AppPaths.Data, "claude-probe")).FullName;
            File.WriteAllText(ConfigFile, folder);
            return folder;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
