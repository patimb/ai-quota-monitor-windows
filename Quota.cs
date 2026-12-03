using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AIQuotaMonitor;

internal enum ProviderStatus { Live, Sim, Off, Err }

internal sealed record QuotaWindow(double Remaining, DateTimeOffset? Reset);
internal sealed record QuotaSnapshot(ProviderStatus Status, string Detail, QuotaWindow? Session = null,
    QuotaWindow? Weekly = null, string? ModelLabel = null)
{
    public static QuotaSnapshot Unavailable(string detail) => new(ProviderStatus.Err, detail);

    public static string? FormatModel(string model, string effort)
    {
        model = model.Trim();
        effort = effort.Trim();
        if (model.Length == 0)
            return null;
        if (effort.Length == 0 || model.EndsWith($"({effort})", StringComparison.OrdinalIgnoreCase))
            return model;

        return $"{model} ({char.ToUpperInvariant(effort[0])}{effort[1..]})";
    }
}

internal interface IQuotaProvider
{
    Task<QuotaSnapshot> ReadAsync(CancellationToken cancellationToken);
}

internal sealed class DashboardState
{
    public ObservableCollection<ProviderState> Cards { get; } =
    [
        new("Claude Code", "Claude subscription", new ClaudeProvider(), QuotaSnapshot.Unavailable("Waiting for Claude Code")),
        new("Codex", "Codex quota", new CodexProvider(), QuotaSnapshot.Unavailable("Waiting for Codex")),
        new("Antigravity", "Gemini Models", new AntigravityProvider(),
            QuotaSnapshot.Unavailable("Waiting for Antigravity")),
        new("Grok", "Grok 4.2", new GrokProvider(), QuotaSnapshot.Unavailable("Waiting for Grok"))
    ];

    public Task RefreshAsync(CancellationToken token, bool manual = false) =>
        Task.WhenAll(Cards.Select(card => card.RefreshAsync(token, manual)));

    public void Tick()
    {
        foreach (var card in Cards)
            card.Tick();
    }
}

internal sealed class ProviderState(string name, string subtitle, IQuotaProvider provider, QuotaSnapshot initial)
    : INotifyPropertyChanged
{
    private const int SimulationSeconds = 20;
    private QuotaSnapshot latest = initial;
    private QuotaSnapshot? simulation;
    private DateTimeOffset simulationEnds;
    private bool refreshing;

    private QuotaSnapshot Visible => simulation ?? latest;
    public string Name { get; } = name;
    public string Subtitle => latest.ModelLabel ?? subtitle;
    public string Status => Visible.Status.ToString().ToUpperInvariant();
    public string Hint
    {
        get
        {
            var hint = Visible.Detail + Visible.Status switch
            {
                ProviderStatus.Off => "\nOFF · Not installed, not signed in or not set up. Fix it in the CLI, then click Refresh.",
                ProviderStatus.Err => "\nERR · The quota read failed. Retries every 5 minutes, or click Refresh.",
                _ => ""
            };
            // Clicking only simulates when there are quotas to simulate from.
            if (provider is not ClaudeProvider && (Visible.Session is not null || Visible.Weekly is not null))
                hint += "\nClick to simulate · Hold 1 second to restore";
            return hint;
        }
    }
    public double SessionPercent => IsDimmed ? 0 : Visible.Session?.Remaining ?? 0;
    public double WeeklyPercent => IsDimmed ? 0 : Visible.Weekly?.Remaining ?? 0;
    public string SessionText => IsDimmed ? "--" : PercentText(Visible.Session);
    public string WeeklyText => IsDimmed ? "--" : PercentText(Visible.Weekly);
    public string WeeklyCompact => $"W {WeeklyText}";
    public string SessionReset => Countdown(Visible.Session, weekly: false);
    public string WeeklyReset => Countdown(Visible.Weekly, weekly: true);
    public ProviderStatus Mode => Visible.Status;
    public bool IsDimmed => Visible.Status is ProviderStatus.Off or ProviderStatus.Err;
    // Displayed (rounded) remaining: 0-10% red (2), 11-20% orange (1), otherwise 0.
    public int LowLevel => AlertLevel(Visible.Session);
    public int WeeklyLowLevel => AlertLevel(Visible.Weekly);
    // The card (border, fill, dot) reflects the most critical quota.
    public int CardLevel => Math.Max(LowLevel, WeeklyLowLevel);
    public bool IsLow => CardLevel > 0;
    public bool IsWeeklyLow => WeeklyLowLevel > 0;
    private int AlertLevel(QuotaWindow? window) => IsDimmed || window is null ? 0
        : Math.Round(window.Remaining) <= 10 ? 2 : Math.Round(window.Remaining) <= 20 ? 1 : 0;
    public bool HasLiveQuota => provider is not GrokProvider;

    // macOS: isWorking = real file activity, or the short pulse after a click (240 ms x 2 x 3).
    public bool IsWorking { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? ResetRequested;
    private static readonly TimeSpan PulseLength = TimeSpan.FromMilliseconds(1440);
    private DateTimeOffset pulseUntil;

    public async Task RefreshAsync(CancellationToken token, bool manual)
    {
        if (refreshing || forced)
            return;

        refreshing = true;
        QuotaSnapshot read;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            read = manual && provider is AntigravityProvider antigravity
                ? await antigravity.ReadCliUsageAsync(timeout.Token)
                : await provider.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (token.IsCancellationRequested)
                return;

            read = QuotaSnapshot.Unavailable($"{Name} quota request timed out");
        }
        catch (Exception)
        {
            read = QuotaSnapshot.Unavailable($"{Name} quota response could not be read");
        }
        finally
        {
            refreshing = false;
        }

        if (forced)
            return;
        latest = read;
        if (simulation is null)
            Notify();
    }

    // --preview-alerts: pins forced values; live reads are ignored from then on.
    private bool forced;
    public void Force(QuotaSnapshot snapshot, bool working = false)
    {
        forced = true;
        simulation = null;
        latest = snapshot;
        pulseUntil = working ? DateTimeOffset.MaxValue : default;
        UpdateWorking();
        Notify();
    }

    public void Consume(bool pulse = true)
    {
        if (pulse)
        {
            pulseUntil = DateTimeOffset.UtcNow + PulseLength;
            UpdateWorking();
        }
        if (provider is ClaudeProvider)
            return;

        var baseline = simulation ?? latest;
        if (baseline.Session is null && baseline.Weekly is null)
            return;

        simulation = new(ProviderStatus.Sim, "Temporary simulation", Reduce(baseline.Session, 7),
            Reduce(baseline.Weekly, 2));
        simulationEnds = DateTimeOffset.UtcNow.AddSeconds(SimulationSeconds);

        Notify();
    }

    // Long press: cancel the simulation and the pulse, then play the reset feedback.
    public void Reset()
    {
        simulation = null;
        pulseUntil = default;
        UpdateWorking();
        Notify();
        ResetRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Restore()
    {
        simulation = null;
        Notify();
    }

    private void UpdateWorking()
    {
        var working = ActivityMonitor.IsActive(Name) || DateTimeOffset.UtcNow < pulseUntil;
        if (working == IsWorking)
            return;
        IsWorking = working;
        PropertyChanged?.Invoke(this, new(nameof(IsWorking)));
    }

    public void Tick()
    {
        UpdateWorking();

        if (simulation is not null && DateTimeOffset.UtcNow >= simulationEnds)
        {
            Restore();
            return;
        }

        PropertyChanged?.Invoke(this, new(nameof(SessionReset)));
        PropertyChanged?.Invoke(this, new(nameof(WeeklyReset)));
    }

    private void Notify() => PropertyChanged?.Invoke(this, new(null));

    private static QuotaWindow? Reduce(QuotaWindow? window, double amount) =>
        window is null ? null : window with { Remaining = Math.Max(0, window.Remaining - amount) };

    private static string PercentText(QuotaWindow? window) =>
        window is null ? "--" : $"{Math.Round(window.Remaining):0}%";

    // macOS formats: H:MM:SS under a day; "Nd Hh" for the session, "Nd HH:MM:SS" for the weekly. Seconds floor.
    private static string Countdown(QuotaWindow? window, bool weekly)
    {
        if (window?.Reset is not { } reset)
            return "--";

        var time = TimeSpan.FromSeconds(Math.Floor((reset - DateTimeOffset.UtcNow).TotalSeconds));
        if (time <= TimeSpan.Zero)
            return "0:00:00";

        if (time.TotalDays < 1)
            return $"{time.Hours}:{time.Minutes:D2}:{time.Seconds:D2}";
        return weekly ? $"{time.Days}d {time.Hours:D2}:{time.Minutes:D2}:{time.Seconds:D2}" : $"{time.Days}d {time.Hours}h";
    }
}

internal static class QuotaJson
{
    public static JsonElement Get(this JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) ? item : default;

    public static string Text(this JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    public static bool TryNumber(this JsonElement value, out double number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out number) && double.IsFinite(number);
    }

    public static JsonElement.ArrayEnumerator Items(this JsonElement value) =>
        (value.ValueKind == JsonValueKind.Array ? value : JsonSerializer.SerializeToElement(Array.Empty<int>())).EnumerateArray();
}
