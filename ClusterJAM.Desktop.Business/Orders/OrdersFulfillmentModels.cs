namespace ClusterJAM.Desktop.Business.Orders;

public static class OrderPaymentStatus
{
    public const string Pending = "PENDING";
    public const string Paid = "PAID";
    public const string Cancelled = "CANCELLED";
    public const string Refunded = "REFUNDED";
    public const string Failed = "FAILED";
}

public static class OrderSagaStep
{
    public const string Completed = "COMPLETADA";
}

public enum OrderFulfillmentAction
{
    None,
    StartProduction,
    MarkReady,
    MarkPickupDelivered,
    DispatchShipment,
    ConfirmShipmentDelivery
}

public sealed record OrderStatusChangeResult(
    OrderDetail Order,
    string ETag,
    bool AcceptedPending);

public sealed record ShipmentDispatchInput(
    string Carrier,
    string TrackingNumber)
{
    public override string ToString() => "ShipmentDispatchInput[redacted]";
}

public static class OrderFulfillmentPolicy
{
    public static bool IsPaidCompletedPurchase(OrderDetail order) =>
        string.Equals(order.SagaStep, OrderSagaStep.Completed, StringComparison.Ordinal)
        && !order.CancellationPending
        && string.Equals(order.PaymentStatus, OrderPaymentStatus.Paid, StringComparison.Ordinal);

    public static OrderFulfillmentAction GetAvailableAction(OrderDetail order)
    {
        if (!IsPaidCompletedPurchase(order))
        {
            return OrderFulfillmentAction.None;
        }

        if (order.Status == OrderStatus.Confirmed)
        {
            return order.ProductionPending
                ? OrderFulfillmentAction.None
                : OrderFulfillmentAction.StartProduction;
        }

        if (order.Status == OrderStatus.Production)
        {
            return OrderFulfillmentAction.MarkReady;
        }

        if (order.Status != OrderStatus.Ready)
        {
            return OrderFulfillmentAction.None;
        }

        if (order.Delivery.Mode == OrderDeliveryMode.Pickup)
        {
            return OrderFulfillmentAction.MarkPickupDelivered;
        }

        if (order.Delivery.Mode == OrderDeliveryMode.Shipping)
        {
            var shipmentState = order.Shipment?.State;
            if (string.IsNullOrEmpty(shipmentState) || shipmentState == OrderShipmentState.Pending)
            {
                return OrderFulfillmentAction.DispatchShipment;
            }
            if (shipmentState == OrderShipmentState.Dispatched)
            {
                return OrderFulfillmentAction.ConfirmShipmentDelivery;
            }
        }

        return OrderFulfillmentAction.None;
    }

    public static string? TargetStatusFor(OrderFulfillmentAction action) => action switch
    {
        OrderFulfillmentAction.StartProduction => OrderStatus.Production,
        OrderFulfillmentAction.MarkReady => OrderStatus.Ready,
        OrderFulfillmentAction.MarkPickupDelivered => OrderStatus.Delivered,
        _ => null
    };
}
