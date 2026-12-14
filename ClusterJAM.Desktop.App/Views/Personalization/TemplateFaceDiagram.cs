using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.App.Views.Personalization;

public sealed class TemplateFaceDiagram : FrameworkElement
{
    private static readonly CultureInfo MxCulture = CultureInfo.GetCultureInfo("es-MX");

    public static readonly DependencyProperty CanvasDimensionsProperty = DependencyProperty.Register(
        nameof(CanvasDimensions),
        typeof(TemplateDimensions),
        typeof(TemplateFaceDiagram),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ZonesProperty = DependencyProperty.Register(
        nameof(Zones),
        typeof(IReadOnlyList<TemplateZone>),
        typeof(TemplateFaceDiagram),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FaceTitleProperty = DependencyProperty.Register(
        nameof(FaceTitle),
        typeof(string),
        typeof(TemplateFaceDiagram),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public TemplateDimensions? CanvasDimensions
    {
        get => (TemplateDimensions?)GetValue(CanvasDimensionsProperty);
        set => SetValue(CanvasDimensionsProperty, value);
    }

    public IReadOnlyList<TemplateZone>? Zones
    {
        get => (IReadOnlyList<TemplateZone>?)GetValue(ZonesProperty);
        set => SetValue(ZonesProperty, value);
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
        if (CanvasDimensions is not { WidthMm: > 0, HeightMm: > 0 } canvas
            || ActualWidth < 80
            || ActualHeight < 80)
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

        var canvasWidthMm = (double)canvas.WidthMm;
        var canvasHeightMm = (double)canvas.HeightMm;
        var scale = Math.Min(availableWidth / canvasWidthMm, availableHeight / canvasHeightMm);
        var drawnWidth = canvasWidthMm * scale;
        var drawnHeight = canvasHeightMm * scale;
        var originX = padding + (availableWidth - drawnWidth) / 2.0;
        var originY = padding + headerHeight + (availableHeight - drawnHeight) / 2.0;

        var surfaceBrush = (Brush)FindResource("SurfaceBackgroundBrush");
        var borderBrush = (Brush)FindResource("BorderSubtleBrush");
        var accentBrush = (Brush)FindResource("BrandAccentBrush");
        var accentSoftBrush = (Brush)FindResource("BrandAccentSoftBrush");
        var primaryTextBrush = (Brush)FindResource("TextPrimaryBrush");
        var secondaryTextBrush = (Brush)FindResource("TextSecondaryBrush");

        var titleText = string.IsNullOrWhiteSpace(FaceTitle)
            ? $"{FormatCm(canvas.WidthMm)} × {FormatCm(canvas.HeightMm)} cm"
            : $"{FaceTitle} ({FormatCm(canvas.WidthMm)} × {FormatCm(canvas.HeightMm)} cm)";
        drawing.DrawText(CreateText(titleText, 12, FontWeights.SemiBold, primaryTextBrush), new Point(padding, 4));

        var planeRect = new Rect(originX, originY, drawnWidth, drawnHeight);
        drawing.DrawRectangle(surfaceBrush, new Pen(borderBrush, 1.5), planeRect);

        var zonePen = new Pen(accentBrush, 1.5);
        foreach (var zone in Zones ?? [])
        {
            var rect = new Rect(
                originX + (double)zone.XMm * scale,
                originY + (double)zone.YMm * scale,
                (double)zone.Dimensions.WidthMm * scale,
                (double)zone.Dimensions.HeightMm * scale);
            drawing.DrawRectangle(accentSoftBrush, zonePen, rect);

            var dimensionsLabel = $"{FormatCm(zone.Dimensions.WidthMm)}×{FormatCm(zone.Dimensions.HeightMm)} cm";
            var surchargeLabel = FormatPrimarySurcharge(zone.Sizes);
            var labelContent = string.IsNullOrEmpty(surchargeLabel)
                ? dimensionsLabel
                : $"{dimensionsLabel}\n{surchargeLabel}";

            var text = CreateText(labelContent, 10, FontWeights.SemiBold, primaryTextBrush);
            text.TextAlignment = TextAlignment.Center;
            text.MaxTextWidth = Math.Max(1, rect.Width - 4);
            text.MaxTextHeight = Math.Max(1, rect.Height - 4);

            var textY = rect.Y + Math.Max(2, (rect.Height - text.Height) / 2.0);
            drawing.PushClip(new RectangleGeometry(rect));
            drawing.DrawText(text, new Point(rect.X + 2, textY));
            drawing.Pop();
        }

        if ((Zones?.Count ?? 0) == 0)
        {
            var empty = CreateText("Sin zonas en esta cara", 11, FontWeights.Normal, secondaryTextBrush);
            drawing.DrawText(
                empty,
                new Point(originX + (drawnWidth - empty.Width) / 2.0, originY + (drawnHeight - empty.Height) / 2.0));
        }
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

    private static string FormatCm(decimal mm) => (mm / 10m).ToString("0.###", MxCulture);

    private static string FormatPrimarySurcharge(IReadOnlyList<TemplateAllowedSize> sizes)
    {
        if (sizes.Count == 0)
        {
            return "";
        }
        var min = sizes.Min(size => size.SurchargeCents);
        var max = sizes.Max(size => size.SurchargeCents);
        return min == max
            ? $"{(min / 100m).ToString("C0", MxCulture)}"
            : $"{(min / 100m).ToString("C0", MxCulture)}–{(max / 100m).ToString("C0", MxCulture)}";
    }
}
