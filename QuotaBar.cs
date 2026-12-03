using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace AIQuotaMonitor;

// macOS QuotaProgressBarView: capsule track, gradient revealed by a mask (never stretched), shimmer, reset flash.
internal sealed class QuotaBar : Grid
{
    private readonly SolidColorBrush track = new(Ui.White(.12));
    private readonly GradientStop from = new(Colors.Transparent, 0);
    private readonly GradientStop to = new(Colors.Transparent, 1);
    private readonly Grid reveal = new();
    private readonly Rectangle shimmer = new() { HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0 };
    private readonly TranslateTransform shimmerX = new();
    private readonly Rectangle flash = new() { Fill = Brushes.White, Opacity = 0, IsHitTestVisible = false };
    private readonly RectangleGeometry mask = new();
    private double fraction;
    private bool shimmering;

    public QuotaBar(double height)
    {
        Height = height;
        var radius = height / 2;
        Children.Add(new Rectangle { Fill = track, RadiusX = radius, RadiusY = radius });
        reveal.Children.Add(new Rectangle
        {
            RadiusX = radius, RadiusY = radius,
            Fill = new LinearGradientBrush(new GradientStopCollection { from, to }, new Point(0, .5), new Point(1, .5))
        });
        shimmer.Fill = new LinearGradientBrush(new GradientStopCollection
        {
            new(Ui.White(0), 0), new(Ui.White(.55), .5), new(Ui.White(0), 1)
        }, new Point(0, .5), new Point(1, .5));
        shimmer.RenderTransform = shimmerX;
        reveal.Children.Add(shimmer);
        flash.RadiusX = flash.RadiusY = radius;
        reveal.Children.Add(flash);
        mask.RadiusX = mask.RadiusY = radius;
        reveal.Clip = mask;
        Children.Add(reveal);
        SizeChanged += (_, _) =>
        {
            mask.BeginAnimation(RectangleGeometry.RectProperty, null);
            mask.Rect = Target();
            if (shimmering)
                StartShimmer();
        };
    }

    private Rect Target() =>
        new(0, 0, fraction > 0 ? Math.Max(ActualHeight, ActualWidth * fraction) : 0, ActualHeight);

    // Normal change: linear 80 ms. Reset: 280 ms ease-out with a white flash (0.78 -> 0, 440 ms).
    public void SetFraction(double value, bool reset = false)
    {
        value = Math.Clamp(value, 0, 1);
        if (value == fraction && !reset)
            return;
        fraction = value;
        if (ActualWidth <= 0)
            return;
        var animation = new RectAnimation(Target(), TimeSpan.FromMilliseconds(reset ? 280 : 80));
        if (reset)
            animation.EasingFunction = Ui.EaseOut;
        mask.BeginAnimation(RectangleGeometry.RectProperty, animation);
        if (reset)
            flash.BeginAnimation(OpacityProperty,
                new DoubleAnimation(.78, 0, TimeSpan.FromMilliseconds(440)) { EasingFunction = Ui.EaseOut });
    }

    // Color change: 250 ms.
    public void SetColors(Color start, Color end, bool dimTrack)
    {
        Ui.Animate(from, start, 250);
        Ui.Animate(to, end, 250);
        Ui.Animate(track, Ui.White(dimTrack ? .08 : .12), 250);
    }

    public void SetShimmer(bool on)
    {
        if (on == shimmering)
            return;
        shimmering = on;
        if (on)
            StartShimmer();
        else
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            fade.Completed += (_, _) =>
            {
                if (!shimmering)
                    shimmerX.BeginAnimation(TranslateTransform.XProperty, null);
            };
            shimmer.BeginAnimation(OpacityProperty, fade);
        }
    }

    // Band max(24, 42 %), from -band across width + band x 1.4, 1.15 s ease-in-out, forever.
    private void StartShimmer()
    {
        var width = ActualWidth;
        if (width <= 0)
            return;
        var band = Math.Max(24, width * .42);
        shimmer.Width = band;
        shimmer.Margin = new Thickness(-band, 0, 0, 0);
        shimmer.BeginAnimation(OpacityProperty, null);
        shimmer.Opacity = 1;
        shimmerX.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, width + band * 1.4,
            TimeSpan.FromSeconds(1.15)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Ui.EaseInOut });
    }
}

internal static class Ui
{
    public static readonly IEasingFunction EaseOut = Frozen(new QuadraticEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction EaseInOut = Frozen(new SineEase { EasingMode = EasingMode.EaseInOut });

    private static IEasingFunction Frozen(EasingFunctionBase ease)
    {
        ease.Freeze();
        return ease;
    }

    public static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static Color Hex(string hex, double alpha) => WithAlpha(Hex(hex), alpha);
    public static Color White(double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), 255, 255, 255);
    public static Color WithAlpha(Color color, double alpha) =>
        Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);

    public static void Animate(SolidColorBrush brush, Color color, int milliseconds) =>
        brush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(color, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = EaseOut });

    public static void Animate(GradientStop stop, Color color, int milliseconds) =>
        stop.BeginAnimation(GradientStop.ColorProperty,
            new ColorAnimation(color, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = EaseOut });

    public static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

// SF Pro lines are about 1.2 x the font size; Segoe UI's default is taller and would overflow the 70-pt card.
internal sealed class LineHeight : System.Windows.Data.IValueConverter
{
    public static readonly LineHeight Instance = new();
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        Math.Ceiling((double)value * 1.2);
    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
