using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

internal sealed class AntigravityProvider : IQuotaProvider
{
    private const string Service = "/exa.language_server_pb.LanguageServerService/";
    private static readonly TimeSpan SnapshotLifetime = TimeSpan.FromMinutes(10);
    private const string RequestBody = """
        {"metadata":{"ideName":"antigravity","extensionName":"antigravity","locale":"en","ideVersion":"unknown"}}
        """;

    // Discovery returns only loopback listeners owned by the recognized app or CLI process.
    // This client is exclusively for the local language server's self-signed TLS certificate.
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        ServerCertificateCustomValidationCallback = (request, _, _, _) =>
            request.RequestUri is { Scheme: "https", Host: "127.0.0.1" }
    });

    private const string Discovery = """
        function Flag($command, $name) {
            $pattern = '(?:^|\s)--' + $name + '(?:=|\s+)(?:"([^"]+)"|([^\s"]+))'
            $match = [regex]::Match($command, $pattern)
            if ($match.Groups[1].Success) { $match.Groups[1].Value }
            elseif ($match.Groups[2].Success) { $match.Groups[2].Value }
        }
        $session = (Get-Process -Id $PID).SessionId
        $filter = "SessionId = $session AND (Name LIKE 'language_server%.exe' OR Name = 'Antigravity.exe' OR Name = 'agy.exe')"
        $processes = @(Get-CimInstance Win32_Process -Filter $filter)
        $apps = @($processes | Where-Object { $_.Name -eq 'Antigravity.exe' -and $_.ExecutablePath })
        $servers = @(foreach ($process in $processes) {
            if (!$process.ExecutablePath) { continue }
            if ($process.Name -eq 'agy.exe') {
                [pscustomobject]@{ process = $process; rank = 1 }
                continue
            }
            if ($process.Name -notlike 'language_server*.exe') { continue }
            $app = $apps | Where-Object {
                $root = (Split-Path -LiteralPath $_.ExecutablePath) + '\resources\'
                $process.ExecutablePath.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)
            } | Select-Object -First 1
            if ($app) {
                $rank = if ($process.ExecutablePath -like '*\resources\bin\*') { 0 } else { 2 }
                [pscustomobject]@{ process = $process; rank = $rank }
            }
        })
        $endpoints = @(foreach ($server in ($servers | Sort-Object rank)) {
            $process = $server.process
            $command = $process.CommandLine
            $httpsPort = Flag $command 'https_server_port'
            $httpPort = Flag $command 'extension_server_port'
            $csrf = Flag $command 'csrf_token'
            $httpCsrf = Flag $command 'extension_server_csrf_token'
            $bridgeAuth = $command -match '(?:^|\s)--read_host_bridge_token_from_stdin(?:\s|$)'
            $listeners = @(Get-NetTCPConnection -OwningProcess $process.ProcessId -State Listen -ErrorAction SilentlyContinue |
                Where-Object { $_.LocalAddress -in '127.0.0.1','0.0.0.0' } |
                Select-Object -ExpandProperty LocalPort -Unique)
            foreach ($port in $listeners) {
                if ($port -eq $httpPort) {
                    $httpToken = if ($httpCsrf) { $httpCsrf } else { $csrf }
                    [pscustomobject]@{ scheme = 'http'; port = $port; token = $httpToken; bridge = $bridgeAuth }
                } elseif (!$httpsPort -or $httpsPort -eq '0' -or $port -eq $httpsPort) {
                    [pscustomobject]@{ scheme = 'https'; port = $port; token = $csrf; bridge = $bridgeAuth }
                }
            }
        })
        ConvertTo-Json -InputObject $endpoints -Compress
        """;

    private (DateTimeOffset CapturedAt, QuotaSnapshot Snapshot)? manualUsage;

    public async Task<QuotaSnapshot> ReadAsync(CancellationToken token)
    {
        var now = DateTimeOffset.UtcNow;
        var cached = manualUsage is { } usage && now - usage.CapturedAt < SnapshotLifetime ? manualUsage : null;
        var reported = await ReadCliStatusLineAsync(token, cached?.CapturedAt).ConfigureAwait(false);
        if (reported is not null)
            return reported;

        if (cached is { } recent)
        {
            var session = recent.Snapshot.Session?.Reset <= now ? null : recent.Snapshot.Session;
            var weekly = recent.Snapshot.Weekly?.Reset <= now ? null : recent.Snapshot.Weekly;
            if (session is not null || weekly is not null)
                return recent.Snapshot with { Session = session, Weekly = weekly };
        }

        // Like Claude /usage and Codex rate limits: ask the official CLI, at most once per snapshot lifetime.
        var agy = AgyExecutable();
        QuotaSnapshot? cliFailure = null;
        if (cached is null && agy is not null)
        {
            var cli = await ReadCliUsageAsync(token).ConfigureAwait(false);
            if (cli.Status is ProviderStatus.Live or ProviderStatus.Off)
                return cli;
            cliFailure = cli;
        }

        var missing = agy is null
            ? new QuotaSnapshot(ProviderStatus.Off, "Antigravity CLI is not installed and no Antigravity app is running")
            : null;
        if (AppPaths.Isolated)
            return cliFailure ?? missing ?? QuotaSnapshot.Unavailable("Antigravity CLI returned no quota data");

        string endpoints;
        try
        {
            endpoints = await LocalProcess.ReadPowerShellAsync(Discovery, token).ConfigureAwait(false);
        }
        catch (System.IO.IOException)
        {
            return QuotaSnapshot.Unavailable("Windows could not inspect the Antigravity language server");
        }

        using var discovery = JsonDocument.Parse(endpoints);
        if (!discovery.RootElement.Items().Any())
            return cliFailure ?? missing ?? QuotaSnapshot.Unavailable("No running Antigravity or agy loopback quota service");

        var failure = "No running Antigravity or agy loopback quota service";
        foreach (var endpoint in discovery.RootElement.Items())
        {
            if (endpoint.Get("bridge").ValueKind == JsonValueKind.True && endpoint.Get("token").Text().Length == 0)
            {
                failure = "Antigravity requires a private desktop host-bridge session";
                continue;
            }

            if (!endpoint.Get("port").TryNumber(out var port) || port is < 1 or > 65535)
                continue;

            var origin = new UriBuilder(endpoint.Get("scheme").Text(), "127.0.0.1", (int)port).Uri;
            var csrf = endpoint.Get("token").Text();
            foreach (var method in new[] { "RetrieveUserQuotaSummary", "GetUserStatus", "GetCommandModelConfigs" })
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, Service + method));
                    request.Content = new StringContent(RequestBody, Encoding.UTF8, "application/json");
                    request.Headers.Add("Connect-Protocol-Version", "1");
                    if (csrf.Length > 0)
                        request.Headers.Add("X-Codeium-Csrf-Token", csrf);

                    using var response = await Client.SendAsync(request, deadline.Token).ConfigureAwait(false);
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    {
                        failure = "Antigravity loopback service rejected the quota request";
                        break;
                    }

                    if (!response.IsSuccessStatusCode)
                        continue;

                    await using var body = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
                    using var json = await JsonDocument.ParseAsync(body, cancellationToken: deadline.Token).ConfigureAwait(false);
                    var quota = method == "RetrieveUserQuotaSummary"
                        ? ParseSummary(json.RootElement) : ParseModels(json.RootElement);
                    if (quota is not null)
                        return quota;

                    failure = "Antigravity did not return measured Gemini Models quota";
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                catch (HttpRequestException) { break; }
                catch (JsonException) { }
            }
        }

        return QuotaSnapshot.Unavailable(failure);
    }

    public async Task<QuotaSnapshot> ReadCliUsageAsync(CancellationToken token)
    {
        var executable = AgyExecutable();
        if (executable is null)
            return await ReadAsync(token).ConfigureAwait(false);

        // The official CLI handles /usage itself and reports tab-separated quota rows.
        var start = LocalProcess.StartInfo(executable, "--settings", """{"disableSlashCommands":false}""",
            "--print-timeout", "12s", "--print", "/usage");
        start.WorkingDirectory = Directory.CreateDirectory(AppPaths.Data).FullName;
        using var process = Process.Start(start)!;
        using var stop = token.Register(() => LocalProcess.Stop(process));
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(token);
        var errors = process.StandardError.ReadToEndAsync(token);
        await Task.WhenAll(output, errors, process.WaitForExitAsync(token)).ConfigureAwait(false);
        if (process.ExitCode != 0)
            return errors.Result.Contains("authentication required", StringComparison.OrdinalIgnoreCase)
                ? new(ProviderStatus.Off, "Sign in to the Antigravity CLI to refresh its quotas")
                : QuotaSnapshot.Unavailable("Antigravity CLI /usage failed");

        QuotaWindow? session = null;
        QuotaWindow? weekly = null;
        var now = DateTimeOffset.UtcNow;
        foreach (var row in output.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = row.TrimEnd('\r').Split('\t');
            if (fields.Length != 4 || fields[0] != "Gemini Models" || !fields[2].EndsWith('%') ||
                !double.TryParse(fields[2][..^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent) ||
                !double.IsFinite(percent) || percent is < 0 or > 100)
                continue;

            DateTimeOffset? reset = DateTimeOffset.TryParse(fields[3], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var time) && time > now ? time : null;
            if (fields[1] == "Five Hour Limit Remaining")
                session = new(percent, reset);
            else if (fields[1] == "Weekly Limit Remaining")
                weekly = new(percent, reset);
        }

        if (session is null && weekly is null)
            return QuotaSnapshot.Unavailable("Antigravity CLI /usage returned no Gemini Models quotas");

        var model = (await ReadCliStatusLineAsync(token).ConfigureAwait(false))?.ModelLabel;
        var quota = new QuotaSnapshot(ProviderStatus.Live, "Antigravity CLI /usage", session, weekly, model);
        manualUsage = (now, quota);
        return quota;
    }

    private static async Task<QuotaSnapshot?> ReadCliStatusLineAsync(CancellationToken token, DateTimeOffset? since = null)
    {
        var file = Path.Combine(AppPaths.Data, "antigravity-quota.json");
        try
        {
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(file, token).ConfigureAwait(false));
            var root = json.RootElement;
            var capturedAt = ReadReset(root.Get("capturedAt"));
            var now = DateTimeOffset.UtcNow;
            if (capturedAt is not { } capture || capture > now || now - capture > SnapshotLifetime || capture < since)
                return null;

            var buckets = root.Get("quota");
            var session = ReadCliBucket(buckets.Get("gemini-5h"), capture, now);
            var weekly = ReadCliBucket(buckets.Get("gemini-weekly"), capture, now);
            var model = root.Get("model");
            return session is null && weekly is null ? null :
                new(ProviderStatus.Live, $"Antigravity CLI status line · reported at {capture.ToLocalTime():HH:mm:ss}",
                    session, weekly, QuotaSnapshot.FormatModel(model.Get("display_name").Text(), model.Get("effort").Text()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static string? AgyExecutable()
    {
        if (AppPaths.TryCliOverride("AGY_CLI_PATH", out var configured))
            return configured;

        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "agy", "bin", "agy.exe");
        return File.Exists(installed) ? installed : null;
    }

    private static QuotaWindow? ReadCliBucket(JsonElement bucket, DateTimeOffset capturedAt, DateTimeOffset now)
    {
        if (bucket.Get("disabled").ValueKind == JsonValueKind.True ||
            !bucket.Get("remaining_fraction").TryNumber(out var fraction) || fraction is < 0 or > 1)
            return null;

        var reset = ReadReset(bucket.Get("reset_time"));
        if (reset is null && bucket.Get("reset_in_seconds").TryNumber(out var seconds) && seconds is > 0 and <= 604800)
            reset = capturedAt.AddSeconds(seconds);
        return reset <= now ? null : new(fraction * 100, reset);
    }

    private static QuotaSnapshot? ParseSummary(JsonElement payload)
    {
        var response = payload.Get("response");
        var groups = response.ValueKind == JsonValueKind.Object ? response.Get("groups") : payload.Get("groups");
        var buckets = groups.Items()
            .Where(group => group.Get("displayName").Text().Contains("Gemini", StringComparison.OrdinalIgnoreCase))
            .SelectMany(group => group.Get("buckets").Items())
            .Where(bucket => bucket.Get("enabled").ValueKind != JsonValueKind.False &&
                bucket.Get("disabled").ValueKind != JsonValueKind.True)
            .Select(bucket =>
            {
                var remaining = bucket.Get("remaining");
                var id = bucket.Get("bucketId").Text().ToLowerInvariant();
                return (Id: id, Cadence: Cadence(bucket, id), Quota: ParseRemaining(remaining, bucket));
            })
            .Where(bucket => bucket.Quota is not null).ToArray();

        QuotaWindow? Select(int minutes, string preferred) => buckets.Where(bucket => bucket.Cadence == minutes)
            .OrderByDescending(bucket => bucket.Id == preferred).ThenBy(bucket => bucket.Quota!.Remaining)
            .Select(bucket => bucket.Quota).FirstOrDefault();

        var session = Select(300, "gemini-5h");
        var weekly = Select(10080, "gemini-weekly");
        return session is null && weekly is null ? null :
            new(ProviderStatus.Live, "Antigravity Gemini Models quota summary", session, weekly);
    }

    private static int Cadence(JsonElement bucket, string id)
    {
        var window = bucket.Get("window");
        var description = (window.ValueKind == JsonValueKind.Object ? window.Get("type").Text() : window.Text())
            .ToLowerInvariant().Replace('_', '-');
        if (window.Get("durationMinutes").TryNumber(out var minutes) && minutes is 300 or 10080)
            return (int)minutes;

        var label = bucket.Get("displayName").Text().ToLowerInvariant();
        var cadence = description.Length == 0 ? $"{id} {label}" : description;
        if (cadence.Contains("week") || cadence.Contains("7d"))
            return 10080;

        return cadence.Contains("5h") || cadence.Contains("5-hour") || cadence.Contains("5 hour") ||
            cadence.Contains("five-hour") || cadence.Contains("session") ? 300 : 0;
    }

    private static QuotaSnapshot? ParseModels(JsonElement payload)
    {
        var status = payload.Get("userStatus");
        if (status.Get("isLoggedIn").ValueKind == JsonValueKind.False)
            return new(ProviderStatus.Off, "No authenticated Antigravity account");

        var models = status.Get("cascadeModelConfigData").Get("clientModelConfigs");
        if (models.ValueKind != JsonValueKind.Array)
            models = payload.Get("clientModelConfigs");
        if (models.ValueKind != JsonValueKind.Array)
            models = payload.Get("cascadeModelConfigData").Get("clientModelConfigs");

        var session = models.Items().Where(model =>
            {
                var label = model.Get("label").Text();
                return label.Contains("Gemini", StringComparison.OrdinalIgnoreCase) &&
                    !label.Contains("image", StringComparison.OrdinalIgnoreCase) &&
                    !label.Contains("lite", StringComparison.OrdinalIgnoreCase) &&
                    !label.Contains("autocomplete", StringComparison.OrdinalIgnoreCase);
            })
            .Select(model => ParseRemaining(model.Get("quotaInfo"), model))
            .Where(quota => quota is not null)
            .OrderBy(quota => quota!.Remaining).FirstOrDefault();
        return session is null ? null : new(ProviderStatus.Live, "Antigravity Gemini model session quotas", session);
    }

    private static QuotaWindow? ParseRemaining(JsonElement remaining, JsonElement bucket)
    {
        if (!remaining.Get("remainingFraction").TryNumber(out var fraction) || fraction is < 0 or > 1)
            return null;

        var reset = ReadReset(remaining.Get("resetTime")) ?? ReadReset(remaining.Get("resetAt")) ??
            ReadReset(remaining.Get("resetsAt")) ?? ReadReset(bucket.Get("resetTime")) ??
            ReadReset(bucket.Get("resetAt")) ?? ReadReset(bucket.Get("resetsAt"));
        return new(fraction * 100, reset);
    }

    private static DateTimeOffset? ReadReset(JsonElement value)
    {
        if (DateTimeOffset.TryParse(value.Text(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
            out var reset))
            return reset;

        if ((value.TryNumber(out var seconds) || value.Get("seconds").TryNumber(out seconds)) &&
            seconds is > 0 and <= 253402300799)
            return DateTimeOffset.FromUnixTimeSeconds((long)seconds);

        return null;
    }
}
