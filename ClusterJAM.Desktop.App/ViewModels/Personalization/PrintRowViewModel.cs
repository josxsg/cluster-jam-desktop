using System.Globalization;
using ClusterJAM.Desktop.Business.Personalization;

namespace ClusterJAM.Desktop.App.ViewModels.Personalization;

public sealed class PrintRowViewModel(AdminPrint print)
{
    public AdminPrint Print => print;

    public Guid Id => print.Id;

    public string Name => print.Name;

    public string DescriptionPreview => string.IsNullOrWhiteSpace(print.Description)
        ? "Sin descripción"
        : print.Description;

    public bool Active => print.Active;

    public string StatusLabel => print.Active ? "Activo" : "Inactivo";

    public string LatestVersionLabel => $"v{print.LatestVersion.Number}";

    public string SurchargeDisplay => FormatMxn(print.LatestVersion.SurchargeCents, print.LatestVersion.Currency);

    public static string FormatMxn(long cents, string currency = "MXN")
    {
        var amount = cents / 100m;
        return $"${amount.ToString("N2", CultureInfo.InvariantCulture)} {currency}";
    }

    public static string FormatInputPesos(long cents) =>
        (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture);
}

public sealed class PrintVersionRowViewModel(PrintVersion version, bool isCurrent)
{
    public PrintVersion Version => version;

    public Guid Id => version.Id;

    public int Number => version.Number;

    public string VersionLabel => isCurrent ? $"v{version.Number} (vigente)" : $"v{version.Number}";

    public string SurchargeDisplay => PrintRowViewModel.FormatMxn(version.SurchargeCents, version.Currency);

    public string FileIdShort => version.FileId.ToString("D")[..8];
}
