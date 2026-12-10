using System.Collections.ObjectModel;
using System.Globalization;
using ClusterJAM.Desktop.App.Infrastructure;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.App.ViewModels.Personalization;

public sealed record TemplateChoice<T>(T Value, string Label);

public sealed class TemplateDimensionsEditor : ObservableObject
{
    private string _widthText;
    private string _heightText;

    public TemplateDimensionsEditor(TemplateDimensions? initial = null)
    {
        _widthText = initial is null ? "" : Format(initial.WidthMm);
        _heightText = initial is null ? "" : Format(initial.HeightMm);
    }

    public string WidthText
    {
        get => _widthText;
        set => SetProperty(ref _widthText, value);
    }

    public string HeightText
    {
        get => _heightText;
        set => SetProperty(ref _heightText, value);
    }

    public TemplateDimensions Read(string label) => new(
        TemplateGeometryValidation.ParseMeasurement(WidthText, label + " ancho"),
        TemplateGeometryValidation.ParseMeasurement(HeightText, label + " alto"));

    public void Clear()
    {
        WidthText = "";
        HeightText = "";
    }

    public static string Format(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

public sealed class TemplateSizeEditor : ObservableObject
{
    private TemplateSizeLabel _label;
    private string _surchargeText;

    public TemplateSizeEditor(TemplateSizeLabel label, TemplateAllowedSize? source = null)
    {
        _label = label;
        Dimensions = new TemplateDimensionsEditor(source?.Dimensions);
        _surchargeText = source is null ? "0" : (source.SurchargeCents / 100m)
            .ToString("0.00", CultureInfo.InvariantCulture);
    }

    public IReadOnlyList<TemplateChoice<TemplateSizeLabel>> Labels
    {
        get;
    } =
    [
        new(TemplateSizeLabel.Small, "Pequeño"), new(TemplateSizeLabel.Medium, "Mediano"),
        new(TemplateSizeLabel.Large, "Grande")
    ];

    public TemplateSizeLabel Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    public TemplateDimensionsEditor Dimensions
    {
        get;
    }

    public string SurchargeText
    {
        get => _surchargeText;
        set => SetProperty(ref _surchargeText, value);
    }

    public TemplateSizeInput Read(string label) =>
        new(Label, Dimensions.Read(label), TemplateGeometryValidation.ParseSurcharge(SurchargeText));
}

public sealed class TemplateZoneEditor : ObservableObject
{
    private readonly Func<bool> _canEdit;
    private string _code;
    private TemplateSide _side;
    private string _xText;
    private string _yText;

    public TemplateZoneEditor(Func<bool> canEdit, string code, TemplateZone? source = null)
    {
        _canEdit = canEdit;
        _code = source?.Code ?? code;
        _side = source?.Side ?? TemplateSide.Front;
        _xText = source is null ? "0" : TemplateDimensionsEditor.Format(source.XMm);
        _yText = source is null ? "0" : TemplateDimensionsEditor.Format(source.YMm);
        Dimensions = new TemplateDimensionsEditor(source?.Dimensions);
        if (source is null)
        {
            Sizes.Add(new TemplateSizeEditor(TemplateSizeLabel.Small));
        }
        else
        {
            foreach (var size in source.Sizes)
            {
                Sizes.Add(new TemplateSizeEditor(size.Label, size));
            }
        }
        AddSizeCommand = new RelayCommand(_ => AddSize(), () => _canEdit() && Sizes.Count < 3);
        RemoveSizeCommand = new RelayCommand(item => RemoveSize(item as TemplateSizeEditor),
            () => _canEdit() && Sizes.Count > 1);
    }

    public IReadOnlyList<TemplateChoice<TemplateSide>> Sides
    {
        get;
    } =
        [new(TemplateSide.Front, "Frente"), new(TemplateSide.Back, "Espalda")];
    public ObservableCollection<TemplateSizeEditor> Sizes { get; } = [];
    public TemplateDimensionsEditor Dimensions
    {
        get;
    }
    public RelayCommand AddSizeCommand
    {
        get;
    }
    public RelayCommand RemoveSizeCommand
    {
        get;
    }

    public string Code
    {
        get => _code;
        set => SetProperty(ref _code, value);
    }

    public TemplateSide Side
    {
        get => _side;
        set => SetProperty(ref _side, value);
    }

    public string XText
    {
        get => _xText;
        set => SetProperty(ref _xText, value);
    }

    public string YText
    {
        get => _yText;
        set => SetProperty(ref _yText, value);
    }

    public TemplateZoneInput Read(int index)
    {
        var label = $"Zona {index + 1}";
        return new TemplateZoneInput(Code.Trim(), Side,
            TemplateGeometryValidation.ParseMeasurement(XText, label + " X", true),
            TemplateGeometryValidation.ParseMeasurement(YText, label + " Y", true),
            Dimensions.Read(label), Sizes.Select((size, position) => size.Read($"{label}, tamaño {position + 1}"))
                .ToArray());
    }

    private void AddSize()
    {
        if (!AddSizeCommand.CanExecute(null))
        {
            return;
        }
        var next = Enum.GetValues<TemplateSizeLabel>().FirstOrDefault(label => Sizes.All(size => size.Label != label));
        Sizes.Add(new TemplateSizeEditor(next));
        RefreshCommands();
    }

    private void RemoveSize(TemplateSizeEditor? item)
    {
        if (RemoveSizeCommand.CanExecute(item) && item is not null)
        {
            Sizes.Remove(item);
            RefreshCommands();
        }
    }

    public void RefreshCommands()
    {
        AddSizeCommand.NotifyCanExecuteChanged();
        RemoveSizeCommand.NotifyCanExecuteChanged();
    }

    public void Clear()
    {
        Code = "";
        XText = "";
        YText = "";
        Dimensions.Clear();
        foreach (var size in Sizes)
        {
            size.Dimensions.Clear();
            size.SurchargeText = "";
        }
        Sizes.Clear();
        RefreshCommands();
    }
}
