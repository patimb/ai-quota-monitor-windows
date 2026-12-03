using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AIQuotaMonitor;

// Clash Your Quotas mark: a yellow (#FACC15) boxing figure, the vector stand-in for SF Symbol figure.boxing.
// Shared by the dashboard button and the Help section so both always match.
internal sealed class BoxingFigure : Viewbox
{
    public static readonly Brush Yellow = Ui.Brush(Ui.Hex("#FACC15"));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(BoxingFigure),
        new PropertyMetadata(11d, (figure, e) => ((BoxingFigure)figure).Width = ((BoxingFigure)figure).Height = (double)e.NewValue));

    public BoxingFigure()
    {
        Width = Height = Size;
        Stretch = Stretch.Uniform;
        var canvas = new Canvas { Width = 16, Height = 16 };
        canvas.Children.Add(new Ellipse { Width = 3.4, Height = 3.4, Fill = Yellow, Margin = new Thickness(8.5, 0.6, 0, 0) });
        canvas.Children.Add(new Ellipse { Width = 3, Height = 3, Fill = Yellow, Margin = new Thickness(13, 4, 0, 0) });
        canvas.Children.Add(new Path
        {
            Stroke = Yellow, StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            Data = Geometry.Parse(
                "M9.4,5.3 L7.6,9.8 M9.1,6.1 L12,6.9 L13.6,5.7 M8.7,6.4 L6.3,7.8 L7.8,9.2 " +
                "M7.6,9.8 L9.9,12.2 L9.7,15 M7.6,9.8 L5.6,12.6 L3.2,14.6")
        });
        Child = canvas;
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }
}
