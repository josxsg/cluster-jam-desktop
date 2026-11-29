using System.Globalization;
using ClusterJAM.Desktop.Business.Catalog;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public sealed class InventoryMovementRowViewModel(InventoryMovement movement)
{
    public InventoryMovement Movement
    {
        get;
    } = movement;

    public Guid Id => Movement.Id;

    public int InventoryVersion => Movement.InventoryVersion;

    public string VersionLabel => $"v{Movement.InventoryVersion}";

    public string TypeLabel => Movement.Type switch
    {
        "ADMIN_ADJUSTMENT" => "Ajuste manual",
        "RESERVATION" or "RESERVE_STOCK" => "Reserva",
        "RESERVATION_RELEASE" or "RELEASE_RESERVATION" => "Liberación",
        "RESERVATION_EXPIRED" => "Reserva expirada",
        "PRODUCTION_CONSUMPTION" or "CONSUME_STOCK" => "Consumo",
        _ => Movement.Type
    };

    public int QuantityDelta => Movement.QuantityDelta;

    public bool IsPositiveDelta => Movement.QuantityDelta > 0;

    public bool IsNegativeDelta => Movement.QuantityDelta < 0;

    public string DeltaLabel => Movement.QuantityDelta > 0
        ? $"+{Movement.QuantityDelta.ToString(CultureInfo.InvariantCulture)}"
        : Movement.QuantityDelta.ToString(CultureInfo.InvariantCulture);

    public string PhysicalTransitionLabel =>
        $"{Movement.PhysicalBefore} → {Movement.PhysicalAfter}";

    public int ReservedQuantity => Movement.ReservedQuantity;

    public int AvailableQuantity => Movement.AvailableQuantity;

    public string Reason => Movement.Reason;

    public string CreatedAtLabel => Movement.CreatedAt.ToLocalTime()
        .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
