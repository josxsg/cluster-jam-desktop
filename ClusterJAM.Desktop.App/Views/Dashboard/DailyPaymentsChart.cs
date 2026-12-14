using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using ClusterJAM.Desktop.App.ViewModels.Dashboard;

namespace ClusterJAM.Desktop.App.Views.Dashboard;

public sealed class DailyPaymentsChart : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<DailyChartPoint>), typeof(DailyPaymentsChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<DailyChartPoint>? Points
    {
        get => (IReadOnlyList<DailyChartPoint>?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (Points is not { Count: > 0 } points || ActualWidth < 120 || ActualHeight < 80)
        {
            return;
        }
        const double left = 52;
        const double top = 12;
        var width = ActualWidth - left - 42;
        var height = ActualHeight - top - 30;
        var baseline = top + height;
        var gridPen = new Pen((Brush)FindResource("BorderSubtleBrush"), 1);
        drawing.DrawLine(gridPen, new Point(left, top), new Point(left + width, top));
        drawing.DrawLine(gridPen, new Point(left, baseline), new Point(left + width, baseline));
        Label(drawing, "máximo", 0, top - 7);
        Label(drawing, "0", 0, baseline - 7);
        DrawSeries(drawing, points.Select(point => point.Payments).ToArray(), width, height, left, top,
            new Pen((Brush)FindResource("BrandAccentBrush"), 2.5));
        var refundsPen = new Pen((Brush)FindResource("ErrorTextBrush"), 2.5) { DashStyle = DashStyles.Dash };
        DrawSeries(drawing, points.Select(point => point.Refunds).ToArray(), width, height, left, top, refundsPen);
        DateLabel(drawing, points[0].Date, left + (points.Count == 1 ? width / 2 : 0), baseline + 6);
        if (points.Count > 1)
        {
            DateLabel(drawing, points[^1].Date, left + width, baseline + 6);
            if (points.Count > 2 && width >= 360)
            {
                var middle = points.Count / 2;
                DateLabel(drawing, points[middle].Date, left + width * middle / (points.Count - 1), baseline + 6);
            }
        }
    }

    private static void DrawSeries(DrawingContext drawing, double[] values,
        double width, double height, double left, double top, Pen pen)
    {
        var points = values.Select((value, index) => new Point(
            left + (values.Length == 1 ? width / 2 : width * index / (values.Length - 1)),
            top + height * (1 - value))).ToArray();
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], false, false);
            context.PolyLineTo(points.Skip(1).ToArray(), true, false);
        }
        geometry.Freeze();
        drawing.DrawGeometry(null, pen, geometry);
        if (points.Length == 1)
        {
            drawing.DrawEllipse(pen.Brush, null, points[0], 3, 3);
        }
    }

    private void DateLabel(DrawingContext drawing, DateOnly date, double x, double y)
    {
        var text = Text(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        drawing.DrawText(text, new Point(x - text.Width / 2, y));
    }

    private void Label(DrawingContext drawing, string label, double x, double y) =>
        drawing.DrawText(Text(label), new Point(x, y));

    private FormattedText Text(string label) => new(label, CultureInfo.GetCultureInfo("es-MX"),
        FlowDirection.LeftToRight, new Typeface((FontFamily)FindResource("AppFont"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11,
        (Brush)FindResource("TextSecondaryBrush"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
