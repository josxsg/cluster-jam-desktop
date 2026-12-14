using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using ClusterJAM.Desktop.Business.Orders;

namespace ClusterJAM.Desktop.App.Views.Orders;

public sealed class ManufacturingFaceDiagram : FrameworkElement
{
    private const double BasePlaneWidthMm = 500.0;
    private const double BasePlaneHeightMm = 700.0;
    private static readonly CultureInfo MxCulture = CultureInfo.GetCultureInfo("es-MX");

    public static readonly DependencyProperty ApplicationsProperty = DependencyProperty.Register(
        nameof(Applications),
        typeof(IReadOnlyList<OrderManufacturingApplication>),
        typeof(ManufacturingFaceDiagram),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FaceTitleProperty = DependencyProperty.Register(
        nameof(FaceTitle),
        typeof(string),
        typeof(ManufacturingFaceDiagram),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<OrderManufacturingApplication>? Applications
    {
        get => (IReadOnlyList<OrderManufacturingApplication>?)GetValue(ApplicationsProperty);
        set => SetValue(ApplicationsProperty, value);
    }

    public string FaceTitle
    {
        get => (string)GetValue(FaceTitleProperty);
        set => SetValue(FaceTitleProperty, value);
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
        if (ActualWidth < 80 || ActualHeight < 80)
        {
            return;
        }

        const double padding = 12;
        const double headerHeight = 20;
        var availableWidth = ActualWidth - padding * 2;
        var availableHeight = ActualHeight - padding * 2 - headerHeight;
        if (availableWidth <= 0 || availableHeight <= 0)
        {
            return;
        }

        var items = Applications ?? [];
        var (planeWidthMm, planeHeightMm) = ComputePlaneBounds(items);
        var scale = Math.Min(availableWidth / planeWidthMm, availableHeight / planeHeightMm);
        var drawnWidth = planeWidthMm * scale;
        var drawnHeight = planeHeightMm * scale;
        var originX = padding + (availableWidth - drawnWidth) / 2.0;
        var originY = padding + headerHeight + (availableHeight - drawnHeight) / 2.0;

        var surfaceBrush = (Brush)FindResource("SurfaceBackgroundBrush");
        var borderBrush = (Brush)FindResource("BorderSubtleBrush");
        var accentBrush = (Brush)FindResource("BrandAccentBrush");
        var accentSoftBrush = (Brush)FindResource("BrandAccentSoftBrush");
        var primaryTextBrush = (Brush)FindResource("TextPrimaryBrush");
        var secondaryTextBrush = (Brush)FindResource("TextSecondaryBrush");

        var title = string.IsNullOrWhiteSpace(FaceTitle)
            ? $"Plano lógico ({planeWidthMm / 10.0:0.#} × {planeHeightMm / 10.0:0.#} cm)"
            : $"{FaceTitle} ({planeWidthMm / 10.0:0.#} × {planeHeightMm / 10.0:0.#} cm)";
        drawing.DrawText(CreateText(title, 12, FontWeights.SemiBold, primaryTextBrush), new Point(padding, 4));

        var planeRect = new Rect(originX, originY, drawnWidth, drawnHeight);
        drawing.DrawRectangle(surfaceBrush, new Pen(borderBrush, 1.5), planeRect);

        var rectPen = new Pen(accentBrush, 1.5);
        var topEdgePen = new Pen(accentBrush, 3.0);
        foreach (var app in items)
        {
            var xPx = originX + (double)app.XMm * scale;
            var yPx = originY + (double)app.YMm * scale;
            var widthPx = (double)app.WidthMm * scale;
            var heightPx = (double)app.HeightMm * scale;
            var centerXPx = originX + (double)app.CenterXMm * scale;
            var centerYPx = originY + (double)app.CenterYMm * scale;

            var rect = new Rect(xPx, yPx, widthPx, heightPx);
            var rotation = new RotateTransform((double)app.RotationDegrees, centerXPx, centerYPx);

            drawing.PushClip(new RectangleGeometry(planeRect));
            drawing.PushTransform(rotation);
            drawing.DrawRectangle(accentSoftBrush, rectPen, rect);
            drawing.DrawLine(topEdgePen, rect.TopLeft, rect.TopRight);

            var label = string.Create(
                CultureInfo.InvariantCulture,
                $"{app.WidthMm / 10m:0.##}×{app.HeightMm / 10m:0.##} cm\n{app.RotationDegrees:0.###}°");
            var text = CreateText(label, 9.5, FontWeights.SemiBold, primaryTextBrush);
            text.TextAlignment = TextAlignment.Center;
            text.MaxTextWidth = Math.Max(1, rect.Width - 4);
            text.MaxTextHeight = Math.Max(1, rect.Height - 4);
            var textY = rect.Y + Math.Max(2, (rect.Height - text.Height) / 2.0);
            drawing.DrawText(text, new Point(rect.X + 2, textY));

            drawing.Pop();
            drawing.Pop();
        }

        if (items.Count == 0)
        {
            var empty = CreateText("Sin aplicaciones en esta cara", 11, FontWeights.Normal, secondaryTextBrush);
            drawing.DrawText(
                empty,
                new Point(originX + (drawnWidth - empty.Width) / 2.0, originY + (drawnHeight - empty.Height) / 2.0));
        }
    }

    public static (double WidthMm, double HeightMm) ComputePlaneBounds(
        IReadOnlyList<OrderManufacturingApplication> applications)
    {
        var width = BasePlaneWidthMm;
        var height = BasePlaneHeightMm;
        foreach (var app in applications)
        {
            var right = (double)(app.XMm + app.WidthMm);
            var bottom = (double)(app.YMm + app.HeightMm);
            if (right > width)
            {
                width = right;
            }
            if (bottom > height)
            {
                height = bottom;
            }
        }
        return (width, height);
    }

    private FormattedText CreateText(string text, double size, FontWeight weight, Brush brush) =>
        new(
            text,
            MxCulture,
            FlowDirection.LeftToRight,
            new Typeface((FontFamily)FindResource("AppFont"), FontStyles.Normal, weight, FontStretches.Normal),
            size,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
