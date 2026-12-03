using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

internal sealed class ClaudeProvider : IQuotaProvider
{
    private static readonly Regex Model = new(
        @"(?<name>(?:Claude )?(?:Opus|Sonnet|Haiku)\b[^·]+?)\s*·\s*Claude (?:Pro|Max|Ultra|Team|Enterprise)\b");
    private static readonly Regex Subscription = new(@"·\s*Claude (?:Pro|Max|Ultra|Team|Enterprise)\b");
    private static readonly Regex Effort = new(@"\b(low|medium|high|xhigh|max)\s*·\s*/effort\b", RegexOptions.IgnoreCase);
    private static readonly Regex Usage = new(@"(?<used>\d{1,3}(?:\.\d+)?)\s*%\s*used\b", RegexOptions.IgnoreCase);
    private static readonly Regex Reset = new(
        @"^Resets\s+(?:(?<date>[A-Za-z]+\s+\d{1,2})(?:,|\s+at)?\s+)?(?<clock>\d{1,2}(?::\d{2})?\s*(?:am|pm))\s+\((?<zone>[^)]+)\)$",
        RegexOptions.IgnoreCase);

    public async Task<QuotaSnapshot> ReadAsync(CancellationToken token)
    {
        var executable = FindExecutable();
        if (executable is null)
            return new(ProviderStatus.Off, "Claude Code CLI is not installed");

        var directory = ClaudeProbe.EnsureFolder();
        if (directory is null)
            return QuotaSnapshot.Unavailable("The Claude Code quota probe folder could not be created");
        if (!Path.IsPathFullyQualified(directory) || directory.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Directory.Exists(directory) ||
            File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint) ||
            Directory.EnumerateFileSystemEntries(directory).Any())
            return QuotaSnapshot.Unavailable("The Claude Code quota probe folder must be an empty local folder");

        return await ClaudeCliTerminal.RunAsync(executable, directory, ReadUsageAsync, token).ConfigureAwait(false);
    }

    private static async Task<QuotaSnapshot> ReadUsageAsync(ChannelReader<string> output, StreamWriter input,
        CancellationToken token)
    {
        var screen = new ClaudeTerminalScreen(ClaudeCliTerminal.Width, ClaudeCliTerminal.Height);
        var stage = ProbeStage.Starting;
        var model = "";
        var effort = "";
        QuotaSnapshot? candidate = null;
        while (true)
        {
            using var settle = candidate is null ? null : CancellationTokenSource.CreateLinkedTokenSource(token);
            settle?.CancelAfter(TimeSpan.FromMilliseconds(500));
            string chunk;
            try
            {
                chunk = await output.ReadAsync(settle?.Token ?? token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (candidate is not null && !token.IsCancellationRequested)
            {
                return candidate;
            }
            catch (ChannelClosedException)
            {
                return candidate ?? QuotaSnapshot.Unavailable("Claude Code closed before returning quota data");
            }

            screen.Apply(chunk);
            var lines = screen.Lines;
            if (stage == ProbeStage.Starting)
            {
                if (lines.Any(line => line.Contains("Accessing workspace:", StringComparison.OrdinalIgnoreCase)))
                    return new(ProviderStatus.Off,
                        $"Open Claude Code once in {ClaudeProbe.EnsureFolder()} and trust that folder");
                if (lines.Any(line => line.Contains("Select login method", StringComparison.OrdinalIgnoreCase) ||
                                      line.Contains("not logged in", StringComparison.OrdinalIgnoreCase)))
                    return new(ProviderStatus.Off, "Sign in to Claude Code to read subscription quotas");

                model = lines.Select(line => Model.Match(line)).FirstOrDefault(match => match.Success)?.Groups["name"].Value ?? model;
                effort = lines.Select(line => Effort.Match(line)).FirstOrDefault(match => match.Success)?.Groups[1].Value ?? effort;
                if (lines.Any(line => line.Contains("Claude Code v", StringComparison.Ordinal)) &&
                    lines.Any(line => line.StartsWith('>') || line.StartsWith('❯')))
                {
                    if (!lines.Any(line => Subscription.IsMatch(line)))
                        return QuotaSnapshot.Unavailable("The Claude Code session did not identify a subscription");

                    // Submit only after the terminal explicitly identifies the built-in slash command.
                    input.Write("/usage");
                    stage = ProbeStage.CompletingCommand;
                }
            }
            else if (stage == ProbeStage.CompletingCommand)
            {
                if (lines.Any(line => line.Contains("/usage", StringComparison.Ordinal) &&
                                      line.Contains("Show session cost", StringComparison.Ordinal)))
                {
                    input.Write('\r');
                    stage = ProbeStage.ReadingUsage;
                }
            }
            else
            {
                if (lines.Any(line => line.Contains("Refreshing usage", StringComparison.OrdinalIgnoreCase)))
                {
                    candidate = null;
                    continue;
                }

                var now = DateTimeOffset.UtcNow;
                var session = ReadWindow(lines, "Current session", now, TimeSpan.FromHours(5));
                var weekly = ReadWindow(lines, "Current week (all models)", now, TimeSpan.FromDays(7));
                candidate = session is null && weekly is null ? null :
                    new(ProviderStatus.Live, "Claude Code /usage · local CLI session", session, weekly,
                        QuotaSnapshot.FormatModel(model, effort));
            }
        }
    }

    private static QuotaWindow? ReadWindow(string[] lines, string title, DateTimeOffset now, TimeSpan duration)
    {
        var index = Array.FindIndex(lines, line => line.Equals(title, StringComparison.OrdinalIgnoreCase));
        if (index < 0 || index + 1 >= lines.Length)
            return null;

        var usage = Usage.Match(lines[index + 1]);
        if (!usage.Success || !double.TryParse(usage.Groups["used"].Value, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var used) || used > 100)
            return null;

        var reset = ReadReset(lines.ElementAtOrDefault(index + 2) ?? "", now, duration);
        return new(100 - used, reset);
    }

    private static DateTimeOffset? ReadReset(string line, DateTimeOffset now, TimeSpan duration)
    {
        var parts = Reset.Match(line);
        var clock = parts.Groups["clock"].Value.Replace(" ", "");
        if (!parts.Success || !TimeZoneInfo.TryFindSystemTimeZoneById(parts.Groups["zone"].Value, out var zone) ||
            !DateTime.TryParseExact(clock, ["h:mmtt", "htt"], CultureInfo.InvariantCulture,
                DateTimeStyles.NoCurrentDateDefault, out var time))
            return null;

        var localNow = TimeZoneInfo.ConvertTime(now, zone);
        var reset = localNow.Date.Add(time.TimeOfDay);
        if (parts.Groups["date"].Success)
        {
            if (!DateTime.TryParseExact($"{parts.Groups["date"].Value} {localNow.Year}", ["MMM d yyyy", "MMMM d yyyy"],
                    CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var day))
                return null;

            reset = day.Add(time.TimeOfDay);
            if (localNow.Month == 12 && day.Month == 1)
                reset = reset.AddYears(1);
        }
        else if (reset <= localNow.DateTime)
        {
            reset = reset.AddDays(1);
        }

        if (zone.IsInvalidTime(reset))
            return null;
        var result = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(reset, zone));
        return result > now && result - now <= duration.Add(TimeSpan.FromMinutes(2)) ? result : null;
    }

    private static string? FindExecutable()
    {
        if (AppPaths.TryCliOverride("CLAUDE_CLI_PATH", out var configured))
            return configured;

        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local", "bin", "claude.exe");
        if (File.Exists(installed))
            return installed;

        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Select(directory => directory.Trim('"')).Where(Path.IsPathFullyQualified)
            .Select(directory => Path.Combine(directory, "claude.exe")).FirstOrDefault(File.Exists);
    }

    private enum ProbeStage { Starting, CompletingCommand, ReadingUsage }
}
