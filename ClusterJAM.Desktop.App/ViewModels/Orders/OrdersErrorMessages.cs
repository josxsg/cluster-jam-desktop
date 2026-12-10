using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public enum OrdersOperation
{
    List,
    ReadDetail,
    ReadManufacturing,
    DownloadArtifact,
    ChangeStatus,
    DispatchShipment,
    ConfirmDelivery
}

public static class OrdersErrorMessages
{
    public static string For(ApiException error, OrdersOperation operation = OrdersOperation.List)
    {
        var message = error.Code switch
        {
            "SESSION_IDLE_TIMEOUT" => "Tu sesión se cerró por inactividad. Vuelve a iniciar sesión.",
            "SESSION_EXPIRED" or "UNAUTHORIZED" or "INVALID_ACCESS_TOKEN" or "INVALID_REFRESH_TOKEN" =>
                "Tu sesión terminó. Vuelve a iniciar sesión.",
            "ADMIN_ROLE_REQUIRED" or "FORBIDDEN" or "INVALID_APP_ROLE" =>
                "No tienes permisos de administrador para gestionar pedidos.",
            "NOT_FOUND" => NotFoundMessage(operation),
            "CONFLICT" => ConflictMessage(operation),
            "PRECONDITION_FAILED" =>
                "El pedido cambió desde que lo abriste. Recarga la versión actual antes de continuar.",
            "PRECONDITION_REQUIRED" =>
                "Falta la revisión vigente (If-Match) del pedido. Recarga el detalle e intenta de nuevo.",
            "UNPROCESSABLE_ENTITY" or "VALIDATION_ERROR" =>
                "Revisa los datos ingresados antes de enviar la operación.",
            "ARTIFACT_LINK_EXPIRED" =>
                "El enlace temporal de descarga venció. Vuelve a intentar para generar uno nuevo.",
            "PAYLOAD_TOO_LARGE" =>
                "El archivo de fabricación supera el tamaño máximo permitido.",
            "BAD_REQUEST" or "INVALID_REQUEST" =>
                "Los parámetros de la solicitud de pedidos no son válidos.",
            "TOO_MANY_REQUESTS" or "RATE_LIMITED" =>
                "Demasiadas solicitudes en poco tiempo. Espera unos segundos antes de volver a intentar.",
            "REQUEST_TIMEOUT" =>
                "El servicio de Pedidos tardó demasiado en responder. Verifica el estado antes de reintentar.",
            "CONNECTION_FAILED" =>
                "No se pudo conectar con el servicio de Pedidos. Revisa la red y la configuración HTTPS.",
            "INVALID_RESPONSE" =>
                "El servicio de Pedidos devolvió una respuesta inesperada.",
            "SERVICE_UNAVAILABLE" =>
                "El servicio de Pedidos no está disponible temporalmente. Intenta más tarde.",
            _ => error.Status switch
            {
                400 => "Los parámetros de la solicitud de pedidos no son válidos.",
                401 => "Tu sesión no es válida. Vuelve a iniciar sesión.",
                403 => "No tienes permisos de administrador para gestionar pedidos.",
                404 => NotFoundMessage(operation),
                409 => ConflictMessage(operation),
                410 => "El enlace temporal de descarga venció. Vuelve a intentar para generar uno nuevo.",
                412 => "El pedido cambió desde que lo abriste. Recarga la versión actual antes de continuar.",
                413 => "El archivo de fabricación supera el tamaño máximo permitido.",
                422 => "Revisa los datos ingresados antes de enviar la operación.",
                428 => "Falta la revisión vigente (If-Match) del pedido. Recarga el detalle e intenta de nuevo.",
                429 => "Demasiadas solicitudes en poco tiempo. Espera unos segundos antes de volver a intentar.",
                >= 500 => "El servicio de Pedidos no está disponible temporalmente. Intenta más tarde.",
                _ => "No se pudo completar la operación de pedidos. Vuelve a intentarlo."
            }
        };

        if (error.RetryAfter is { } delay)
        {
            message = $"{message} Espera al menos {Math.Ceiling(delay.TotalSeconds)} segundos.";
        }

        return message;
    }

    public static string FormatFieldError(string apiField, string serverDetail) =>
        apiField.ToLowerInvariant() switch
        {
            "carrier" => "Paquetería no válida (1 a 80 caracteres permitidos).",
            "trackingnumber" => "Número de guía no válido (A-Z, 0-9, ., _ o -, máx. 100).",
            "status" => "El estado destino no es válido para este pedido.",
            _ => string.IsNullOrWhiteSpace(serverDetail) ? "Valor no válido." : "Valor no válido."
        };

    private static string NotFoundMessage(OrdersOperation operation) => operation switch
    {
        OrdersOperation.ReadDetail or OrdersOperation.ChangeStatus or OrdersOperation.DispatchShipment
            or OrdersOperation.ConfirmDelivery =>
            "El pedido solicitado no existe o ya no está disponible.",
        OrdersOperation.ReadManufacturing =>
            "No se encontró información de fabricación para esta línea del pedido.",
        OrdersOperation.DownloadArtifact =>
            "El archivo de fabricación solicitado no existe o ya no está disponible.",
        _ => "No se encontró el recurso solicitado en Pedidos."
    };

    private static string ConflictMessage(OrdersOperation operation) => operation switch
    {
        OrdersOperation.ChangeStatus =>
            "El estado actual del pedido o su modalidad de entrega no permiten esa transición.",
        OrdersOperation.DispatchShipment =>
            "No se puede registrar el despacho: el pedido debe estar pagado, en Listo, con modalidad Envío y sin un despacho distinto previo.",
        OrdersOperation.ConfirmDelivery =>
            "No se puede confirmar la entrega: el envío debe estar registrado como Enviado con paquetería.",
        _ => "La operación entra en conflicto con el estado actual del pedido."
    };
}
