using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Orders;

public enum OrdersOperation
{
    List,
    ReadDetail,
    ReadManufacturing,
    DownloadArtifact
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
                "No tienes permisos de administrador para consultar pedidos.",
            "NOT_FOUND" => NotFoundMessage(operation),
            "ARTIFACT_LINK_EXPIRED" =>
                "El enlace temporal de descarga venció. Vuelve a intentar para generar uno nuevo.",
            "PAYLOAD_TOO_LARGE" =>
                "El archivo de fabricación supera el tamaño máximo permitido.",
            "BAD_REQUEST" or "INVALID_REQUEST" =>
                "Los parámetros de consulta de pedidos no son válidos.",
            "TOO_MANY_REQUESTS" or "RATE_LIMITED" =>
                "Demasiadas solicitudes en poco tiempo. Espera unos segundos antes de volver a intentar.",
            "REQUEST_TIMEOUT" =>
                "El servicio de Pedidos tardó demasiado en responder. Vuelve a intentarlo.",
            "CONNECTION_FAILED" =>
                "No se pudo conectar con el servicio de Pedidos. Revisa la red y la configuración HTTPS.",
            "INVALID_RESPONSE" =>
                "El servicio de Pedidos devolvió una respuesta inesperada.",
            "SERVICE_UNAVAILABLE" =>
                "El servicio de Pedidos no está disponible temporalmente. Intenta más tarde.",
            _ => error.Status switch
            {
                400 => "Los parámetros de consulta de pedidos no son válidos.",
                401 => "Tu sesión no es válida. Vuelve a iniciar sesión.",
                403 => "No tienes permisos de administrador para consultar pedidos.",
                404 => NotFoundMessage(operation),
                410 => "El enlace temporal de descarga venció. Vuelve a intentar para generar uno nuevo.",
                413 => "El archivo de fabricación supera el tamaño máximo permitido.",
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

    private static string NotFoundMessage(OrdersOperation operation) => operation switch
    {
        OrdersOperation.ReadDetail => "El pedido solicitado no existe o ya no está disponible.",
        OrdersOperation.ReadManufacturing =>
            "No se encontró información de fabricación para esta línea del pedido.",
        OrdersOperation.DownloadArtifact =>
            "El archivo de fabricación solicitado no existe o ya no está disponible.",
        _ => "No se encontró el recurso solicitado en Pedidos."
    };
}
