using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Xml.Linq;

namespace AIQuotaMonitor;

public partial class QuotaCard : UserControl
{
    public static readonly DependencyProperty IsDetailedProperty = DependencyProperty.Register(
        nameof(IsDetailed), typeof(bool), typeof(QuotaCard),
        new PropertyMetadata(true, (card, _) => ((QuotaCard)card).ApplyMode(animate: true)));

    private static readonly Geometry OpenAiBlossom = LoadOpenAiBlossom();
    private static readonly Color BadgeIdle = Ui.Hex("#1A1C26");
    private readonly DispatcherTimer hold = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly QuotaBar sessionBar = new(5.5);
    private readonly QuotaBar weeklyBar = new(4.5);
    private readonly SolidColorBrush surfaceFill = new(Ui.Hex("#13151B"));
    private readonly SolidColorBrush surfaceBorder = new(Ui.White(.11));
    private readonly SolidColorBrush badgeFill = new(BadgeIdle);
    private readonly SolidColorBrush badgeStroke = new();
    private readonly SolidColorBrush percentBrush = new(Colors.White);
    private Color accent = Colors.Gray, bright = Colors.White;
    private ProviderState? state;
    private Point pressPoint;
    private bool glowing, lowPulsing, flashing, wasActiveLook;

    public QuotaCard()
    {
        InitializeComponent();
        CodexMark.Data = OpenAiBlossom;
        SessionHost.Child = sessionBar;
        WeeklyHost.Child = weeklyBar;
        Surface.Background = surfaceFill;
        Surface.BorderBrush = surfaceBorder;
        Badge.Fill = badgeFill;
        Badge.Stroke = badgeStroke;
        SessionPercent.Foreground = percentBrush;
        SetBinding(IsDetailedProperty, new System.Windows.Data.Binding(nameof(MainWindow.IsDetailed))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(
                System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(MainWindow), 1)
        });
        DataContextChanged += (_, _) => Attach(DataContext as ProviderState);
        Loaded += (_, _) => Refresh();
        hold.Tick += (_, _) =>
        {
            hold.Stop();
            if (Card.IsMouseCaptured)
                Reset();
        };
        ApplyMode(animate: false);
    }

    public bool IsDetailed
    {
        get => (bool)GetValue(IsDetailedProperty);
        set => SetValue(IsDetailedProperty, value);
    }

    private void Attach(ProviderState? next)
    {
        if (state is not null)
        {
            state.PropertyChanged -= StateChanged;
            state.ResetRequested -= PlayReset;
        }
        state = next;
        if (state is null)
            return;
        state.PropertyChanged += StateChanged;
        state.ResetRequested += PlayReset;

        var name = state.Name;
        ClaudeMark.Visibility = name == "Claude Code" ? Visibility.Visible : Visibility.Collapsed;
        CodexMark.Visibility = name == "Codex" ? Visibility.Visible : Visibility.Collapsed;
        AntigravityMark.Visibility = name == "Antigravity" ? Visibility.Visible : Visibility.Collapsed;
        GrokMark.Visibility = name == "Grok" ? Visibility.Visible : Visibility.Collapsed;
        HermesMark.Visibility = name == "Hermes" ? Visibility.Visible : Visibility.Collapsed;
        AtlasMark.Visibility = name == "Atlas" ? Visibility.Visible : Visibility.Collapsed;
        (accent, bright) = name switch
        {
            "Claude Code" => (Ui.Hex("#FF7A2E"), Ui.Hex("#FFA857")),
            "Codex" => (Ui.Hex("#F0F0F0"), Ui.Hex("#F0F0F0")),
            "Antigravity" => (Ui.Hex("#0FE0FF"), Ui.Hex("#73F5FF")),
            "Hermes" => (Ui.Hex("#D4AF37"), Ui.Hex("#F6DE8D")),
            "Atlas" => (Ui.Hex("#C9CED6"), Ui.Hex("#EEF1F5")), // silver white
            _ => (Ui.Hex("#B794F6"), Ui.Hex("#D1BDFF"))
        };
        // Hermes keeps its own gold ring instead of the thin accent badge border.
        badgeStroke.Color = name == "Hermes" ? Colors.Transparent : Ui.WithAlpha(accent, .35);
        Halo.Stroke = Ui.Brush(accent);
        Arc.Stroke = Ui.Brush(Mix(bright, Colors.White, .45));
        CardHaloShadow.Color = accent;
        Refresh();
    }

    private void StateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(ProviderState.IsWorking))
            Refresh();
    }

    // Card states, by priority: flash > ERR > OFF > low > working > idle.
    private void Refresh()
    {
        if (state is null)
            return;
        var mode = state.Mode;
        var working = state.IsWorking;
        var low = state.IsLow;
        var level = state.CardLevel;

        var (fill, border) = mode switch
        {
            ProviderStatus.Err => (Ui.Hex("#1C1112"), Ui.Hex("#FF5752", .45)),
            ProviderStatus.Off => (Ui.Hex("#111216"), Ui.White(.09)),
            _ when low => (level == 1 ? Ui.Hex("#211A0F") : Ui.Hex("#211113"), Tone(level, "#FF403B", .65)),
            _ when working && !state.IsDimmed => (Ui.Hex("#13151B"), Ui.WithAlpha(accent, .80)),
            _ => (Ui.Hex("#13151B"), Ui.White(.11))
        };
        // Becoming active: ease-out 0.25 s. Becoming idle: immediate.
        var activeLook = working && !state.IsDimmed && !low;
        var instant = wasActiveLook && !activeLook;
        wasActiveLook = activeLook;
        SetColor(surfaceFill, fill, instant);
        if (!flashing)
            SetColor(surfaceBorder, Card.IsKeyboardFocused ? Ui.White(.45) : border, instant);
        var percent = mode switch
        {
            ProviderStatus.Err => Ui.Hex("#FF6B66", .75),
            ProviderStatus.Off => Ui.White(.42),
            _ when state.LowLevel > 0 => Tone(state.LowLevel, "#FF4D42"),
            _ when working => bright,
            _ => Colors.White
        };
        Ui.Animate(percentBrush, percent, 250);
        WeeklyPercent.Foreground = Ui.Brush(state.IsDimmed ? percent :
            state.IsWeeklyLow ? Tone(state.WeeklyLowLevel, "#FF4D42") : Ui.White(.92));
        // Compact "W xx%": same weekly alert tone (default #9EFFFFFF from the XAML).
        WeeklyCompact.Foreground = Ui.Brush(state.IsDimmed ? Ui.White(.62) :
            state.IsWeeklyLow ? Tone(state.WeeklyLowLevel, "#FF4D42") : Ui.Hex("#FFFFFF", .80));

        var (badgeText, badgeBack, badgeLine) = mode switch
        {
            ProviderStatus.Live => (Ui.Hex("#3DE08F"), Ui.Hex("#145233", .62), Ui.Hex("#3DE08F", .42)),
            ProviderStatus.Sim => (Ui.Hex("#59BDFF"), Ui.Hex("#123866", .65), Ui.Hex("#59BDFF", .45)),
            ProviderStatus.Err => (Ui.Hex("#FF5C57"), Ui.Hex("#61141A", .65), Ui.Hex("#FF5C57", .48)),
            _ => (Ui.Hex("#A3A3A3"), Ui.White(.10), Ui.White(.22))
        };
        ModeText.Foreground = Ui.Brush(badgeText);
        ModeBadge.Background = Ui.Brush(badgeBack);
        ModeBadge.BorderBrush = Ui.Brush(badgeLine);

        UpdateBar(sessionBar, state.SessionPercent, state.LowLevel);
        UpdateBar(weeklyBar, state.WeeklyPercent, state.WeeklyLowLevel);
        sessionBar.SetShimmer(working && !state.IsDimmed && state.HasQuota);
        weeklyBar.SetShimmer(working && !state.HasLiveQuota && !state.IsDimmed && state.HasQuota);
        ApplyQuotaLayout();

        SetGlow(working);
        SetAtlasFloat(state.Name == "Atlas" && state.IsRealActive);
        // Active card: 0.85 px accent border (above) + a faint static outer halo; alerts keep priority.
        CardHalo.Visibility = working && !state.IsDimmed && !low ? Visibility.Visible : Visibility.Collapsed;
        SetLowDot(level);
    }

    private static void SetColor(SolidColorBrush brush, Color color, bool instant)
    {
        if (instant)
        {
            brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            brush.Color = color;
        }
        else
            Ui.Animate(brush, color, 250);
    }

    private void UpdateBar(QuotaBar bar, double percent, int level)
    {
        if (state!.IsDimmed)
            bar.SetColors(Ui.WithAlpha(Gray(.45), .6), Ui.WithAlpha(Gray(.55), .6), dimTrack: true);
        else if (level > 0)
            bar.SetColors(level == 1 ? Ui.Hex("#D97706") : Ui.Hex("#E0242E"), Tone(level, "#FF4D47"), dimTrack: false);
        else
            bar.SetColors(Ui.WithAlpha(accent, .85), bright, dimTrack: false);
        bar.SetFraction(percent / 100);
    }

    // Active agent: thin ring around the logo in the agent's own color, slow opacity breathing.
    // No blur effect, no scale, no layout change; 30 fps cap; reduced motion keeps it static.
    private void SetGlow(bool on)
    {
        if (on == glowing)
            return;
        glowing = on;
        if (on && SystemParameters.ClientAreaAnimation)
        {
            var breathe = new DoubleAnimation(.35, .95, TimeSpan.FromSeconds(1.2))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Ui.EaseInOut };
            Timeline.SetDesiredFrameRate(breathe, 30);
            Halo.BeginAnimation(OpacityProperty, breathe);
        }
        else if (on)
        {
            Halo.BeginAnimation(OpacityProperty, null);
            Halo.Opacity = .8;
        }
        else
            Halo.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)) { EasingFunction = Ui.EaseOut });
    }

    // §4.4: ring 1 -> 2.3 and 0.85 -> 0 over 0.95 s; core 1 -> 0.45 over 0.55 s, autoreverse.
    private void SetLowDot(int level)
    {
        var on = level > 0;
        if (on)
        {
            var color = Tone(level, "#FF3B30");
            LowRing.Fill = LowCore.Fill = Ui.Brush(color);
            if (LowCore.Effect is System.Windows.Media.Effects.DropShadowEffect shadow)
                shadow.Color = color;
        }
        LowDot.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on == lowPulsing)
            return;
        lowPulsing = on;
        var ring = on ? Forever(1, 2.3, TimeSpan.FromSeconds(.95)) : null;
        LowRingScale.BeginAnimation(ScaleTransform.ScaleXProperty, ring);
        LowRingScale.BeginAnimation(ScaleTransform.ScaleYProperty, ring);
        LowRing.BeginAnimation(OpacityProperty, on ? Forever(.85, 0, TimeSpan.FromSeconds(.95)) : null);
        LowCore.BeginAnimation(OpacityProperty, on ? new DoubleAnimation(1, .45, TimeSpan.FromSeconds(.55))
            { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Ui.EaseInOut } : null);
    }

    // §4.3, §3.2 and §2.1: badge pop, white ring, arc sweep, bar flash, white border flash.
    private void PlayReset(object? sender, EventArgs e)
    {
        Keyframes(BadgeScale, [1, 1.18, .96, 1], [0, .35, .72, 1], .34);
        var ring = TimeSpan.FromSeconds(.45);
        RingScale.BeginAnimation(ScaleTransform.ScaleXProperty, Once(.92, 1.46, ring));
        RingScale.BeginAnimation(ScaleTransform.ScaleYProperty, Once(.92, 1.46, ring));
        ResetRing.BeginAnimation(OpacityProperty, Once(.95, 0, ring));

        // Stroke end 0 -> 1 from the top, clockwise: a dash the length of the circle, revealed by its offset.
        var length = Math.PI * (Arc.Width - Arc.StrokeThickness) / Arc.StrokeThickness;
        Arc.StrokeDashArray = new DoubleCollection { length, length };
        Arc.BeginAnimation(Shape.StrokeDashOffsetProperty,
            new DoubleAnimation(length, 0, TimeSpan.FromSeconds(.28)) { EasingFunction = Ui.EaseOut });
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(.56) };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.55)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), Ui.EaseOut));
        Arc.BeginAnimation(OpacityProperty, fade);

        if (state is not null)
        {
            sessionBar.SetFraction(state.SessionPercent / 100, reset: true);
            weeklyBar.SetFraction(state.WeeklyPercent / 100, reset: true);
        }

        flashing = true;
        surfaceBorder.BeginAnimation(SolidColorBrush.ColorProperty, null);
        surfaceBorder.Color = Ui.White(.8);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            flashing = false;
            surfaceBorder.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(CurrentBorder(), TimeSpan.FromMilliseconds(350)) { EasingFunction = Ui.EaseOut });
        };
        timer.Start();
    }

    // Orange (#F59E0B) for 11-20%, same treatment as the red 0-10% alert.
    private static Color Tone(int level, string red, double alpha = 1) =>
        level == 1 ? Ui.Hex("#F59E0B", alpha) : Ui.Hex(red, alpha);

    private Color CurrentBorder() => state switch
    {
        { Mode: ProviderStatus.Err } => Ui.Hex("#FF5752", .45),
        { Mode: ProviderStatus.Off } => Ui.White(.09),
        { IsLow: true } low => Tone(low.CardLevel, "#FF403B", .65),
        { IsWorking: true, IsDimmed: false } => Ui.WithAlpha(accent, .80),
        _ => Ui.White(.11)
    };

    // Detailed 70, Compact 50; mode change ease-out 0.25 s.
    private void ApplyMode(bool animate)
    {
        var height = IsDetailed ? 80d : 58d;
        WeeklyBlock.Visibility = IsDetailed ? Visibility.Visible : Visibility.Collapsed;
        ApplyQuotaLayout();
        if (animate && IsLoaded)
            BeginAnimation(HeightProperty, new DoubleAnimation(height, TimeSpan.FromMilliseconds(250)) { EasingFunction = Ui.EaseOut });
        else
        {
            BeginAnimation(HeightProperty, null);
            Height = height;
        }
    }

    // Atlas: light float (1.2 px, 1.6 s) only while real activity is detected; static when unknown.
    private bool floating;
    private void SetAtlasFloat(bool on)
    {
        if (on == floating)
            return;
        floating = on;
        var bob = on && SystemParameters.ClientAreaAnimation
            ? new DoubleAnimation(0, -1.2, TimeSpan.FromSeconds(1.6))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Ui.EaseInOut }
            : null;
        if (bob is not null)
            Timeline.SetDesiredFrameRate(bob, 30);
        AtlasBob.BeginAnimation(TranslateTransform.YProperty, bob);
    }

    // Quota agents: bars and "W xx%". Hermes: real runtime text in place of the bars, no percentages.
    private void ApplyQuotaLayout()
    {
        var quota = state?.HasQuota != false;
        SessionHost.Visibility = quota ? Visibility.Visible : Visibility.Collapsed;
        InfoText.Visibility = quota ? Visibility.Collapsed : Visibility.Visible;
        WeeklyHost.Visibility = quota ? Visibility.Visible : Visibility.Collapsed;
        WeeklyCompact.Visibility = quota && !IsDetailed ? Visibility.Visible : Visibility.Collapsed;
    }

    private static DoubleAnimation Forever(double from, double to, TimeSpan time) =>
        new(from, to, time) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Ui.EaseOut };

    private static DoubleAnimation Once(double from, double to, TimeSpan time) =>
        new(from, to, time) { EasingFunction = Ui.EaseOut };

    private static void Keyframes(ScaleTransform scale, double[] values, double[] times, double seconds)
    {
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds) };
            for (var i = 0; i < values.Length; i++)
                animation.KeyFrames.Add(new EasingDoubleKeyFrame(values[i], KeyTime.FromPercent(times[i]), Ui.EaseOut));
            scale.BeginAnimation(property, animation);
        }
    }

    private static Color Gray(double level) => Color.FromRgb((byte)(level * 255), (byte)(level * 255), (byte)(level * 255));

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * amount), (byte)(a.G + (b.G - a.G) * amount), (byte)(a.B + (b.B - a.B) * amount));

    private static Geometry LoadOpenAiBlossom()
    {
        using var asset = Application.GetResourceStream(
            new Uri("Assets/OpenAI-Blossom-White.svg", UriKind.Relative)).Stream;
        var svg = XDocument.Load(asset).Root!;
        var path = svg.Element(svg.Name.Namespace + "path")!.Attribute("d")!.Value;
        var geometry = Geometry.Parse("F1 " + path);
        geometry.Freeze();
        return geometry;
    }

    // Click and long press are exclusive; the press is cancelled beyond 14 px of movement.
    private void Press(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        pressPoint = e.GetPosition(this);
        if (Card.CaptureMouse())
            hold.Start();
    }

    private void Track(object sender, MouseEventArgs e)
    {
        if (hold.IsEnabled && (e.GetPosition(this) - pressPoint).Length > 14)
        {
            hold.Stop();
            Card.ReleaseMouseCapture();
        }
    }

    private void Release(object sender, MouseButtonEventArgs e)
    {
        if (!Card.IsMouseCaptured)
            return;

        e.Handled = true;
        var clicked = hold.IsEnabled;
        hold.Stop();
        Card.ReleaseMouseCapture();
        if (clicked)
            Tap();
    }

    private void CancelPress(object sender, MouseEventArgs e) => hold.Stop();
    private void ActivateCard(object sender, RoutedEventArgs e) => Tap();
    private void FocusChanged(object sender, KeyboardFocusChangedEventArgs e) => Refresh();

    private void RestoreFromKeyboard(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.R)
        {
            e.Handled = true;
            Reset();
        }
    }

    // §4.2 + §5.2: bounce 0.22 s and a 1.44 s working pulse; reduced motion skips the pulse.
    // Click: bounce + pulse + details panel. Ctrl+click: the former 20 s usage simulation.
    private void Tap()
    {
        var motion = SystemParameters.ClientAreaAnimation;
        if (state?.IsUnavailable == true)
            AppLinks.Open(AtlasProvider.ChatGptUrl); // Atlas: nothing to detail, open it in ChatGPT
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            state?.Consume(pulse: motion);
        else
        {
            if (motion)
                state?.Pulse();
            if (state is not null && Window.GetWindow(this) is MainWindow window)
                window.ShowAgentDetails(state);
        }
        if (motion)
            Keyframes(BadgeScale, [1, .86, 1.05, 1], [0, .35, .75, 1], .22);
    }

    private void Reset() => state?.Reset();
}
