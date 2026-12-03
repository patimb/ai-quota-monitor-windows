using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace AIQuotaMonitor;

internal static class WindowsLoginStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AI Quota Monitor";

    public static bool? ReadEnabled()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            return run?.GetValue(ValueName) is string { Length: > 0 };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            using var existing = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            existing?.DeleteValue(ValueName, throwOnMissingValue: false);
            return;
        }

        var executable = Environment.ProcessPath ?? throw new IOException("The application path is unavailable.");
        var command = $"\"{executable}\"";
        if (string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            command += $" \"{typeof(WindowsLoginStartup).Assembly.Location}\"";

        using var run = Registry.CurrentUser.CreateSubKey(RunKey, writable: true)
            ?? throw new IOException("The Windows startup key is unavailable.");
        run.SetValue(ValueName, command, RegistryValueKind.String);
    }
}
