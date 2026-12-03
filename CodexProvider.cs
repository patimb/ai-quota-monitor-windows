using System;
using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

internal sealed class CodexProvider : IQuotaProvider
{
    public async Task<QuotaSnapshot> ReadAsync(CancellationToken token)
    {
        var executable = await FindExecutableAsync(token).ConfigureAwait(false);
        if (executable is null)
            return new(ProviderStatus.Off, "Codex CLI is not installed");

        using var process = Process.Start(LocalProcess.StartInfo(executable, "app-server", "--listen", "stdio://"))!;
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        using var stop = token.Register(() => LocalProcess.Stop(process));
        try
        {
            var initialized = await RequestAsync(process, 1, "initialize", new
            {
                clientInfo = new { name = "ai_quota_monitor", title = "AI Quota Monitor", version = "0.1.0" }
            }, token).ConfigureAwait(false);
            if (initialized.Get("error").ValueKind == JsonValueKind.Object)
                return QuotaSnapshot.Unavailable("Codex App Server rejected initialization");

            await SendAsync(process, new { method = "initialized" }, token).ConfigureAwait(false);
            var account = await RequestAsync(process, 2, "account/read", new { refreshToken = false }, token)
                .ConfigureAwait(false);
            if (account.Get("error").ValueKind == JsonValueKind.Object)
                return QuotaSnapshot.Unavailable("Codex App Server could not read the current account");

            var identity = account.Get("result").Get("account");
            if (identity.ValueKind == JsonValueKind.Null)
                return new(ProviderStatus.Off, "No authenticated Codex account");
            if (identity.Get("type").Text() is not ("chatgpt" or "chatgptAuthTokens"))
                return QuotaSnapshot.Unavailable("This Codex account does not expose ChatGPT quota");

            var read = await RequestAsync(process, 3, "account/rateLimits/read", null, token).ConfigureAwait(false);
            var error = read.Get("error");
            if (error.ValueKind == JsonValueKind.Object)
            {
                var message = error.Get("message").Text();
                if (message.Contains("401", StringComparison.Ordinal) || message.Contains("unauthenticated", StringComparison.OrdinalIgnoreCase))
                    return new(ProviderStatus.Off, "Codex rejected the current authentication");

                return QuotaSnapshot.Unavailable("Codex App Server returned an error for account/rateLimits/read");
            }

            var result = read.Get("result");
            var bucket = result.Get("rateLimitsByLimitId").Get("codex");
            if (bucket.ValueKind != JsonValueKind.Object)
                bucket = result.Get("rateLimits");

            var windows = new[] { bucket.Get("primary"), bucket.Get("secondary") };
            var session = ParseWindow(windows.FirstOrDefault(IsSession));
            var weekly = ParseWindow(windows.FirstOrDefault(IsWeekly));
            if (session is null && weekly is null)
                return QuotaSnapshot.Unavailable("Codex reported no five-hour or weekly quota");

            var model = await ReadConfiguredModelAsync(process, token).ConfigureAwait(false);
            return new(ProviderStatus.Live, model is null ? "Codex App Server" : "Codex App Server · configured model",
                session, weekly, model);
        }
        catch (IOException) when (!token.IsCancellationRequested)
        {
            return QuotaSnapshot.Unavailable("Codex App Server stopped before returning quota data");
        }
        finally
        {
            LocalProcess.Stop(process);
        }
    }

    private static async Task<string?> ReadConfiguredModelAsync(Process process, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var response = await RequestAsync(process, 4, "config/read", new { includeLayers = false },
                deadline.Token).ConfigureAwait(false);
            var config = response.Get("result").Get("config");
            return QuotaSnapshot.FormatModel(FormatModelName(config.Get("model").Text()),
                config.Get("model_reasoning_effort").Text());
        }
        catch (Exception ex) when (ex is IOException or JsonException or OperationCanceledException)
        {
            return null;
        }
    }

    private static string FormatModelName(string model)
    {
        model = model.Trim();
        var match = Regex.Match(model, @"^gpt-(?<version>[0-9]+(?:\.[0-9]+)*)(?:-(?<variant>[a-z]+(?:-[a-z]+)*))?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success)
            return model;

        var version = match.Groups["version"].Value;
        var variant = match.Groups["variant"].Value.Replace('-', ' ').ToLowerInvariant();
        return variant.Length == 0
            ? $"GPT-{version}"
            : $"GPT-{version} {CultureInfo.InvariantCulture.TextInfo.ToTitleCase(variant)}";
    }

    private static bool IsSession(JsonElement window) =>
        window.Get("windowDurationMins").TryNumber(out var minutes) && minutes == 300;

    private static bool IsWeekly(JsonElement window) =>
        window.Get("windowDurationMins").TryNumber(out var minutes) && minutes == 10080;

    private static QuotaWindow? ParseWindow(JsonElement window)
    {
        if (!window.Get("usedPercent").TryNumber(out var used))
            return null;

        var seconds = window.Get("resetsAt");
        DateTimeOffset? reset = seconds.TryNumber(out var timestamp) && timestamp is > 0 and <= 253402300799
            ? DateTimeOffset.FromUnixTimeSeconds((long)timestamp) : null;
        return new(Math.Clamp(100 - used, 0, 100), reset);
    }

    private static async Task<JsonElement> RequestAsync(Process process, int id, string method, object? arguments,
        CancellationToken token)
    {
        var message = arguments is null ? (object)new { id, method } : new { id, method, @params = arguments };
        await SendAsync(process, message, token).ConfigureAwait(false);
        while (await process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false) is { } line)
        {
            JsonDocument response;
            try
            {
                response = JsonDocument.Parse(line);
            }
            catch (JsonException)
            {
                continue; // Ignore log lines the server may print between responses.
            }

            using var _ = response;
            if (response.RootElement.Get("id").TryNumber(out var responseId) && responseId == id)
                return response.RootElement.Clone();
        }

        token.ThrowIfCancellationRequested();
        throw new IOException("Codex App Server closed its output.");
    }

    private static async Task SendAsync(Process process, object message, CancellationToken token)
    {
        var payload = JsonSerializer.Serialize(message);
        await process.StandardInput.WriteLineAsync(payload.AsMemory(), token).ConfigureAwait(false);
        await process.StandardInput.FlushAsync(token).ConfigureAwait(false);
    }

    private static async Task<string?> FindExecutableAsync(CancellationToken token)
    {
        if (AppPaths.TryCliOverride("CODEX_CLI_PATH", out var configured))
            return configured;

        var commands = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in commands.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim('"'), "codex.exe");
            if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate))
                return candidate;
        }

        if (AppPaths.Isolated)
            return null;

        var package = await LocalProcess.ReadPowerShellAsync(
            "$p = Get-AppxPackage -Name OpenAI.Codex | Select-Object -First 1; " +
            "if ($p) { Join-Path $p.InstallLocation 'app\\resources\\codex.exe' }", token).ConfigureAwait(false);
        var packaged = package.Trim();
        return File.Exists(packaged) ? packaged : null;
    }
}

internal static class LocalProcess
{
    public static ProcessStartInfo StartInfo(string executable, params string[] arguments)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        return info;
    }

    public static async Task<string> ReadPowerShellAsync(string script, CancellationToken token)
    {
        var executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        using var process = Process.Start(StartInfo(executable, "-NoProfile", "-NonInteractive", "-Command",
            "[Console]::OutputEncoding = [Text.Encoding]::UTF8; $ErrorActionPreference = 'Stop'; " + script))!;
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        process.StandardInput.Close();
        using var stop = token.Register(() => Stop(process));
        var output = await process.StandardOutput.ReadToEndAsync(token).ConfigureAwait(false);
        await process.WaitForExitAsync(token).ConfigureAwait(false);
        if (process.ExitCode != 0)
            throw new IOException("Windows process discovery failed.");

        return output;
    }

    public static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }
}
