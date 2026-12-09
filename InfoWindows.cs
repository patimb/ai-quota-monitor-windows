using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AIQuotaMonitor;

// About (macOS layout, five social icons) and Help & User Guide.
internal static class InfoWindows
{
    private const string Copyright = "Copyright © 2026 Patrick Imbault. All rights reserved.";
    private static readonly Dictionary<string, Window> Open = [];
    private static readonly Brush Text = Ui.Brush(Ui.Hex("#E8E8EB"));
    private static readonly Brush Muted = Ui.Brush(Ui.Hex("#BDBDC3"));
    private static readonly Brush Link = Ui.Brush(Ui.Hex("#5AA9FF"));
    private static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");

    public static string Version => typeof(InfoWindows).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    // §7: 330 wide, padding 20/24, hidden title bar, above the pinned dashboard. Light, like the macOS capture.
    public static void ShowAbout(Window owner)
    {
        const string title = "About AI Quota Monitor";
        if (Open.TryGetValue(title, out var existing))
        {
            existing.Activate();
            return;
        }

        var primary = Ui.Brush(Ui.Hex("#1D1D1F"));
        var secondary = Ui.Brush(Ui.Hex("#6E6E73"));
        var stack = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        var icon = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/AIQuotaMonitor.ico"),
            BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(frame => frame.PixelWidth).First();
        stack.Children.Add(new Image { Source = icon, Width = 64, Height = 64, Margin = new Thickness(0, 0, 0, 10) });
        stack.Children.Add(Line("AI Quota Monitor", 14, primary, FontWeights.Bold, bottom: 4));
        stack.Children.Add(Line($"Version {Version}", 11, secondary, bottom: 12));

        var website = new Hyperlink(new Run(AppLinks.WebsiteLabel))
        {
            Foreground = Ui.Brush(Ui.Hex("#0067C0")), TextDecorations = null, ToolTip = AppLinks.Website
        };
        website.MouseEnter += (_, _) => website.TextDecorations = TextDecorations.Underline;
        website.MouseLeave += (_, _) => website.TextDecorations = null;
        website.Click += (_, _) => AppLinks.Open(AppLinks.Website);
        var websiteLine = Line("", 11, primary, bottom: 8);
        websiteLine.Inlines.Add(website);
        stack.Children.Add(websiteLine);

        var socials = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (id, name, url) in AppLinks.Socials)
            socials.Children.Add(SocialIcon(id, name, url, secondary, primary, first: socials.Children.Count == 0));
        stack.Children.Add(socials);
        stack.Children.Add(Line(Copyright, 10, secondary));

        var close = new Button
        {
            Width = 22, Height = 22, Cursor = Cursors.Hand, ToolTip = "Close", HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0), IsCancel = true,
            Foreground = secondary, Focusable = false,
            Template = PlainButton(),
            Content = new Path { Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), Stroke = secondary, StrokeThickness = 1.3,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        AutomationName(close, "Close");
        var surface = new Grid();
        surface.Children.Add(stack);
        surface.Children.Add(close);

        var window = Frame(title, 330, owner, new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(12), Child = surface,
            BorderBrush = Ui.Brush(Ui.Hex("#22000000")), BorderThickness = new Thickness(0.5),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = .35 }
        });
        window.Topmost = true;
        close.Click += (_, _) => window.Close();
        window.Show();
        window.Activate();
    }

    // 24 x 24 hit area, 16 x 16 glyph; hover: primary color, scale 1.15, up 1, ease-out 0.15 s.
    private static Button SocialIcon(string id, string name, string url, Brush idle, Brush hover, bool first)
    {
        var glyph = new Path
        {
            Data = Geometry.Parse(AppLinks.Glyph(id)), Width = 16, Height = 16, Stretch = Stretch.Uniform, Fill = idle
        };
        var scale = new ScaleTransform();
        var lift = new TranslateTransform();
        var button = new Button
        {
            Width = 24, Height = 24, Margin = new Thickness(first ? 0 : 10, 0, 0, 0), Cursor = Cursors.Hand,
            ToolTip = name, Content = glyph, Template = PlainButton(), RenderTransformOrigin = new Point(.5, .5),
            RenderTransform = new TransformGroup { Children = { scale, lift } }
        };
        AutomationName(button, name);
        void Hover(bool on)
        {
            var time = TimeSpan.FromMilliseconds(150);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(on ? 1.15 : 1, time) { EasingFunction = Ui.EaseOut });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(on ? 1.15 : 1, time) { EasingFunction = Ui.EaseOut });
            lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(on ? -1 : 0, time) { EasingFunction = Ui.EaseOut });
            glyph.Fill = on ? hover : idle;
        }
        button.MouseEnter += (_, _) => Hover(true);
        button.MouseLeave += (_, _) => Hover(false);
        button.Click += (_, _) => AppLinks.Open(url);
        return button;
    }

    public static void ShowHelp(Window owner)
    {
        var body = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        foreach (var (heading, text) in Guide)
        {
            body.Children.Add(Line(heading, 13, Text, FontWeights.SemiBold, 12, TextAlignment.Left));
            body.Children.Add(Line(text, 12, Muted, FontWeights.Normal, 4, TextAlignment.Left));
        }

        // §7.3: Clash section, with the same boxing mark as the dashboard button.
        var clashHeading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        clashHeading.Children.Add(Line("Clash Your Quotas", 13, Text, FontWeights.SemiBold, 0, TextAlignment.Left));
        clashHeading.Children.Add(new BoxingFigure { Size = 14, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(clashHeading);
        body.Children.Add(Line("Tired of AI quotas? Blow off some steam! Click the boxing button to play Clash Your Quotas.",
            12, Muted, FontWeights.Normal, 4, TextAlignment.Left));
        var clash = new Hyperlink(new Run(AppLinks.Clash)) { Foreground = Link, ToolTip = AppLinks.Clash };
        clash.Click += (_, _) => AppLinks.Open(AppLinks.Clash);
        var clashLine = Line("", 12, Muted, FontWeights.Normal, 2, TextAlignment.Left);
        clashLine.Inlines.Add(clash);
        body.Children.Add(clashLine);

        Show("AI Quota Monitor Help & User Guide", 560, new ScrollViewer
        {
            Content = body, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        }, owner);
    }

    private static readonly (string Heading, string Text)[] Guide =
    [
        ("Overview",
            "AI Quota Monitor shows the remaining five-hour and weekly quotas of your AI coding agents in one compact " +
            "window. It runs locally and reads quotas through each provider's official command-line tool."),
        ("Providers",
            "Claude Code, Codex and Antigravity show measured quotas. Hermes has no quota: its card shows the real state " +
            "read from Hermès Control (connectivity, model, running or idle, run counts), every 10 seconds, read-only, " +
            "with no model call. Its icon is the Hermes Desktop portrait inside a gold ring. Each card shows the provider's " +
            "current model and reasoning level when the CLI reports them."),
        ("Missions",
            "The line under each card shows the agent's assigned mission (left) and its real activity (right: Active or " +
            "Running in green, otherwise Idle or Offline). A mission is an assignment, not a sign of activity. Right-click a " +
            "card or its mission line to edit the mission or restore the default. Missions are stored locally in " +
            "%LOCALAPPDATA%\\AI Quota Monitor\\missions.json."),
        ("Statuses",
            "LIVE: measured quota. SIM: simulated values. OFF: the CLI is not installed, not signed in or not set up. " +
            "ERR: the quota read failed. Hover over a card to see the reason and what to do next. Missing values show --. " +
            "A pulsing red dot and red bars mean less than 10% of the five-hour quota is left."),
        ("Quotas",
            "The large number is the remaining five-hour quota, with its bar and reset countdown. The Weekly row shows the " +
            "remaining weekly quota (W in Compact mode). Countdowns update every second."),
        ("Refresh",
            "Quotas refresh at startup and every five minutes. The Refresh button reads them immediately. Antigravity " +
            "quotas are read at most once every ten minutes unless you refresh manually."),
        ("Interactions",
            "Click a card to open its details panel (status, model, mission, real action, quotas or Hermes runs); the card " +
            "pulses for 1.4 seconds. On Codex and Antigravity, Ctrl+click simulates usage for " +
            "20 seconds: 7 points off the five-hour quota and 2 off the weekly one; each click restarts the 20 seconds. " +
            "Hold a card for one second, or focus it and press R, to restore the measured values. Claude Code keeps its " +
            "measured values. Drag the bar to move the window."),
        ("Animations",
            "While an agent is working, its icon glows with a pulsing halo, its bar shimmers, its border and percentage take " +
            "the agent's color. Activity comes from local conversation files and uses no quota. It turns off 25 seconds after " +
            "the last write."),
        ("Display, capture and shortcuts",
            "The tall button switches between Compact and Detailed modes. The camera copies the dashboard to the clipboard " +
            "as a high-resolution PNG and shows a checkmark. The pin keeps the window on top; the minus button hides it to the " +
            "notification area. The yellow boxing button opens Clash Your Quotas. Right-click the bar or the notification-area " +
            "icon for About and this guide. The shield shows HomeGuard (read-only, every 15 s): green no alert, orange " +
            "non-critical alert, pulsing red with a count for critical alerts, gray when HomeGuard is unavailable; hover for " +
            "the list, click to open it in Edge. The TB pill is kept for parity with macOS; Windows has no Touch Bar."),
        ("Launch at login",
            "Turn on Launch at login from the dashboard or notification-area menu to start the monitor when you sign in to Windows. " +
            "It is off by default."),
        ("Local CLI data sources",
            "Claude Code: the built-in /usage command, run in safe mode in a dedicated empty folder that the app creates under " +
            "%LOCALAPPDATA%\\AI Quota Monitor\\claude-probe. Open Claude Code there once and trust it. " +
            "Codex: the Codex App Server rate limits, using your ChatGPT sign-in. " +
            "Antigravity: the official agy CLI (agy --print /usage) or its status-line feed. " +
            "No prompt is sent to any model, no credentials are stored by this app, and nothing is installed automatically.")
    ];

    private static void Show(string title, double width, UIElement content, Window owner)
    {
        if (Open.TryGetValue(title, out var existing))
        {
            existing.Activate();
            return;
        }

        var ok = new Button
        {
            Content = "OK", Width = 76, Height = 26, IsDefault = true, IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0),
            Foreground = Text, Background = Ui.Brush(Ui.Hex("#343438")), BorderBrush = Ui.Brush(Ui.Hex("#696970")),
            Cursor = Cursors.Hand
        };
        var layout = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
        var heading = Line(title, 12, Muted, FontWeights.SemiBold, 0, TextAlignment.Left);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(ok, Dock.Bottom);
        layout.Children.Add(heading);
        layout.Children.Add(ok);
        layout.Children.Add(new Border { Margin = new Thickness(0, 12, 0, 0), Child = content });

        var window = Frame(title, width, owner, new Border
        {
            Background = Ui.Brush(Ui.Hex("#18181A")), BorderBrush = Ui.Brush(Ui.Hex("#333338")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = layout
        });
        ok.Click += (_, _) => window.Close();
        window.Show();
        window.Activate();
    }

    // Left-click on a card: live details (refreshed every second while open). Read-only, no extra provider call.
    public static void ShowAgentDetails(Window owner, ProviderState agent, Action editMission)
    {
        var title = $"{agent.Name} details";
        if (Open.TryGetValue(title, out var existing))
        {
            existing.Activate();
            return;
        }

        var rows = new Grid();
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        rows.ColumnDefinitions.Add(new ColumnDefinition());
        var values = new System.Collections.Generic.List<(TextBlock Value, Func<string> Read)>();
        void Row(string label, Func<string> read, Brush? color = null)
        {
            var index = rows.RowDefinitions.Count;
            rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = Line(label, 12, Muted, FontWeights.Medium, 6, TextAlignment.Left);
            var value = Line(read(), 12, color ?? Text, FontWeights.SemiBold, 6, TextAlignment.Left);
            Grid.SetRow(name, index);
            Grid.SetRow(value, index);
            Grid.SetColumn(value, 1);
            rows.Children.Add(name);
            rows.Children.Add(value);
            values.Add((value, read));
        }

        string Ago(DateTimeOffset? time) => time is not { } t ? "none since the monitor started"
            : (DateTimeOffset.UtcNow - t).TotalSeconds < 60 ? $"{(int)(DateTimeOffset.UtcNow - t).TotalSeconds} s ago"
            : $"{(int)(DateTimeOffset.UtcNow - t).TotalMinutes} min ago ({t.ToLocalTime():HH:mm})";

        Row("Status", () => agent.Status);
        Row("Model", () => agent.Subtitle);
        Row("Mission", () => agent.Mission);
        Row("Real activity", () => agent.ActivityText);
        var activity = values[^1].Value;
        void Tint() => activity.Foreground = agent.IsRealActive ? Ui.Brush(Ui.Hex("#5BE6A0")) : Text;
        Tint();
        if (agent.HasQuota)
        {
            Row("Last local write", () => Ago(agent.LastActivity));
            Row("5-hour quota", () => $"{agent.SessionText} · reset in {agent.SessionReset}");
            Row("Weekly quota", () => $"{agent.WeeklyText} · reset in {agent.WeeklyReset}");
        }
        else
        {
            Row("Control", () => agent.InfoLine.Length > 0 ? agent.InfoLine : "Control offline");
            Row("Runs", () => agent.RunsDetail);
            Row("Quota", () => "None: Hermes has no quota to show");
        }
        Row("Source", () => agent.Detail);

        var edit = new Button
        {
            Content = "Edit mission…", Height = 26, Padding = new Thickness(12, 0, 12, 0), Cursor = Cursors.Hand,
            Foreground = Text, Background = Ui.Brush(Ui.Hex("#2A2A2E")), BorderBrush = Ui.Brush(Ui.Hex("#696970")),
            Margin = new Thickness(0, 0, 8, 0)
        };
        var close = new Button
        {
            Content = "Close", Width = 76, Height = 26, IsDefault = true, IsCancel = true, Cursor = Cursors.Hand,
            Foreground = Text, Background = Ui.Brush(Ui.Hex("#343438")), BorderBrush = Ui.Brush(Ui.Hex("#696970"))
        };
        var layout = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
        layout.Children.Add(Line(title, 13, Text, FontWeights.SemiBold, 0, TextAlignment.Left));
        layout.Children.Add(rows);
        layout.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0), Children = { edit, close }
        });

        var window = Frame(title, 420, owner, new Border
        {
            Background = Ui.Brush(Ui.Hex("#18181A")), BorderBrush = Ui.Brush(Ui.Hex("#333338")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = layout
        });
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            foreach (var (value, read) in values)
                value.Text = read();
            Tint();
        };
        timer.Start();
        window.Closed += (_, _) => timer.Stop();
        edit.Click += (_, _) => editMission();
        close.Click += (_, _) => window.Close();
        window.Show();
        window.Activate();
    }

    // Right-click > Edit mission: one line, Enter saves, Esc cancels; stored locally by MissionStore.
    public static void ShowMissionEditor(Window owner, string agent, string current, string fallback, Action<string> save)
    {
        var title = $"{agent} mission";
        if (Open.TryGetValue(title, out var existing))
        {
            existing.Activate();
            return;
        }

        var box = new TextBox
        {
            Text = current, MaxLength = MissionStore.MaxLength, FontSize = 13, Padding = new Thickness(6, 4, 6, 4),
            Foreground = Text, Background = Ui.Brush(Ui.Hex("#232327")), BorderBrush = Ui.Brush(Ui.Hex("#4A4A52")),
            CaretBrush = Text, Margin = new Thickness(0, 10, 0, 0)
        };
        AutomationName(box, "Mission");
        Button Action(string label, bool primary) => new()
        {
            Content = label, Width = 76, Height = 26, Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand,
            Foreground = Text, BorderBrush = Ui.Brush(Ui.Hex("#696970")),
            Background = Ui.Brush(Ui.Hex(primary ? "#3A3A40" : "#2A2A2E")), IsDefault = primary, IsCancel = !primary
        };
        var ok = Action("Save", true);
        var cancel = Action("Cancel", false);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0), Children = { cancel, ok }
        };
        var layout = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
        layout.Children.Add(Line(title, 12, Muted, FontWeights.SemiBold, 0, TextAlignment.Left));
        layout.Children.Add(Line($"What this agent is assigned to. It is not its real activity. Empty restores \"{fallback}\".",
            11, Muted, FontWeights.Normal, 4, TextAlignment.Left));
        layout.Children.Add(box);
        layout.Children.Add(buttons);

        var window = Frame(title, 340, owner, new Border
        {
            Background = Ui.Brush(Ui.Hex("#18181A")), BorderBrush = Ui.Brush(Ui.Hex("#333338")),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = layout
        });
        ok.Click += (_, _) =>
        {
            save(box.Text);
            window.Close();
        };
        cancel.Click += (_, _) => window.Close();
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        window.Show();
        window.Activate();
    }

    private static Window Frame(string title, double width, Window owner, Border content)
    {
        var window = new Window
        {
            Title = title, Width = width + 24, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, Topmost = owner.Topmost, Icon = owner.Icon, UseLayoutRounding = true,
            FontFamily = Font, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new Border { Padding = new Thickness(12), Child = content }
        };
        if (owner.IsVisible && owner.WindowState == WindowState.Normal)
        {
            window.Owner = owner;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        window.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                window.DragMove();
        };
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                window.Close();
        };
        window.Closed += (_, _) => Open.Remove(title);
        Open[title] = window;
        return window;
    }

    private static ControlTemplate PlainButton()
    {
        var template = new ControlTemplate(typeof(Button));
        var root = new FrameworkElementFactory(typeof(Border));
        root.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        root.AppendChild(presenter);
        template.VisualTree = root;
        return template;
    }

    private static void AutomationName(DependencyObject element, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(element, name);

    private static TextBlock Line(string text, double size, Brush color, FontWeight? weight = null, double top = 0,
        TextAlignment alignment = TextAlignment.Center, double bottom = 0) => new()
    {
        Text = text, FontSize = size, Foreground = color, FontWeight = weight ?? FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap, TextAlignment = alignment, Margin = new Thickness(0, top, 0, bottom)
    };
}
