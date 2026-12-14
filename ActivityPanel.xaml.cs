using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AIQuotaMonitor.Activity;

namespace AIQuotaMonitor;

public partial class ActivityPanel : System.Windows.Controls.UserControl
{
    private readonly DispatcherTimer timer = new() { Interval = ActivityService.Interval };

    public ActivityPanel()
    {
        InitializeComponent();
        timer.Tick += (_, _) => Render();
        // Runs only while visible: a closed panel costs nothing.
        IsVisibleChanged += (_, _) => { if (IsVisible) { Render(); timer.Start(); } else timer.Stop(); };
    }

    internal sealed record RowView(string AgentName, Brush AgentBrush, string ModelProject, string Title, string Instruction,
        string Activity, string ResultPart, string StatusText, Brush StatusBrush, string StatusReason, string Timing)
    {
        public string ActivityAndResult => Activity + ResultPart;
        public string Summary => $"{AgentName} {Title}, {StatusText}";
    }

    private static Brush Frozen(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex)!; b.Freeze(); return b; }
    private static readonly Dictionary<AgentKind, Brush> Identity = new()
    {
        [AgentKind.Claude] = Frozen("#E9A27A"), [AgentKind.Codex] = Frozen("#8FB8FF"), [AgentKind.Antigravity] = Frozen("#C4A8FF"),
    };
    private static readonly Dictionary<SessionStatus, (string Glyph, string Label, Brush Brush)> State = new()
    {
        [SessionStatus.Active] = ("●", "Actif", Frozen("#6EE0A8")),
        [SessionStatus.Waiting] = ("◐", "En attente", Frozen("#F0C36B")),
        [SessionStatus.Done] = ("✓", "Terminé", Frozen("#B4BECE")),
        [SessionStatus.Blocked] = ("▲", "Bloqué", Frozen("#FF8A8A")),
        [SessionStatus.Unknown] = ("?", "Inconnu", Frozen("#B4BECE")),
    };

    internal static string Span(TimeSpan t) =>
        t.TotalSeconds < 60 ? $"{Math.Max(0, (int)t.TotalSeconds)} s" :
        t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min" :
        t.TotalHours < 48 ? $"{(int)t.TotalHours} h {t.Minutes:00}" : $"{(int)t.TotalDays} j";

    private void Render()
    {
        var now = DateTimeOffset.UtcNow;
        var sessions = ActivityService.Store.Sessions().Take(40).ToList();
        Rows.ItemsSource = sessions.Select(s =>
        {
            var (glyph, label, brush) = State[s.Status];
            var inferred = s.Basis == StatusBasis.Inferred && s.Status != SessionStatus.Unknown;
            return new RowView(
                s.Agent switch { AgentKind.Claude => "Claude Code", AgentKind.Codex => "Codex", _ => "Antigravity" }, Identity[s.Agent],
                "  " + string.Join(" · ", new[] { s.Model, s.Project }.Where(x => x.Length > 0)),
                s.Title.Length > 0 ? s.Title : "(conversation sans titre)",
                s.LastInstruction.Length > 0 ? s.LastInstruction : "—",
                s.CurrentActivity.Length > 0 ? s.CurrentActivity : "—",
                s.LastResult.Length > 0 ? "   ·   " + s.LastResult : "",
                $"{glyph} {label}{(inferred ? " (déduit)" : "")}", brush, s.StatusReason,
                s.StartedAt is null ? "—" : $"{Span(now - s.StartedAt.Value)} · il y a {Span(now - (s.LastActivityAt ?? s.StartedAt.Value))}");
        }).ToList();
        Empty.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var counts = string.Join(" · ", sessions.GroupBy(s => s.Agent).Select(g => $"{g.Key switch { AgentKind.Claude => "Claude Code", AgentKind.Codex => "Codex", _ => "Antigravity" }} {g.Count()}"));
        var age = ActivityService.Store.LastRefresh == default ? "lecture en cours" : $"actualisé il y a {Span(now - ActivityService.Store.LastRefresh)}";
        Header.Text = $"{sessions.Count} sessions ({counts}) · {age} · " +
            (ActivityService.McpListening ? $"MCP lecture seule 127.0.0.1:{ActivityService.McpPort}" : "MCP indisponible");
        TokenButton.IsEnabled = ActivityService.Token is not null;
    }

    private void CopyToken(object sender, RoutedEventArgs e)
    {
        if (ActivityService.Token is not { } token) return;
        System.Windows.Clipboard.SetText(token);
        TokenButton.Content = "Jeton copié";
    }
}
