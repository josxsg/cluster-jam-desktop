using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Personalization;

public enum PrintsOperation
{
    List,
    ReadDetail,
    CreatePrint,
    UpdatePrint,
    ListVersions,
    CreateVersion,
    UploadFile,
    LoadThumbnail
}

public static class PersonalizationErrorMessages
{
    public static string For(ApiException error, PrintsOperation operation = PrintsOperation.List)
    {
        var message = error.Code switch
        {
            "SESSION_IDLE_TIMEOUT" => "Tu sesión se cerró por inactividad. Vuelve a iniciar sesión.",
            "SESSION_EXPIRED" or "UNAUTHORIZED" or "INVALID_ACCESS_TOKEN" or "INVALID_REFRESH_TOKEN" =>
                "Tu sesión terminó. Vuelve a iniciar sesión.",
            "ADMIN_ROLE_REQUIRED" or "FORBIDDEN" or "INVALID_APP_ROLE" =>
                "No tienes permisos de administrador para gestionar estampados.",
            "PRINT_NOT_FOUND" or "PRINT_VERSION_NOT_FOUND" or "PRINT_FILE_NOT_FOUND" or "FILE_NOT_FOUND"
                or "NOT_FOUND" => NotFoundMessage(operation),
            "PRINT_VERSION_CONFLICT" =>
                "Se publicó otra versión del estampado mientras trabajabas. Recarga el registro antes de publicar una nueva versión.",
            "PRINT_VERSION_LIMIT" =>
                "El estampado alcanzó el número máximo de versiones permitido.",
            "FILE_NOT_READY" =>
                operation == PrintsOperation.LoadThumbnail
                    ? "La miniatura todavía está en generación por el servidor. Intenta recargarla en unos segundos."
                    : "El archivo de imagen aún no está disponible en almacenamiento. Vuelve a intentarlo.",
            "PRINT_PRECONDITION_FAILED" or "PRECONDITION_FAILED" =>
                "El estampado cambió desde que lo abriste. Recarga la versión actual antes de guardar.",
            "PRINT_PRECONDITION_REQUIRED" or "INVALID_PRINT_PRECONDITION" or "PRECONDITION_REQUIRED" =>
                "Falta la revisión vigente (If-Match) del estampado. Recarga el detalle e intenta de nuevo.",
            "UPLOAD_BODY_TOO_LARGE" or "PAYLOAD_TOO_LARGE" =>
                "La imagen supera el límite máximo permitido de 10 MB.",
            "UNSUPPORTED_MEDIA_TYPE" or "INVALID_MULTIPART" or "IMAGE_READ_FAILED" or "INVALID_PRINT_FILE" =>
                "El archivo no es una imagen PNG o JPEG válida dentro de los límites permitidos (máx. 8192 px y 16 MP).",
            "INVALID_PRINT_DATA" or "UNPROCESSABLE_ENTITY" or "VALIDATION_ERROR" =>
                "Revisa los datos ingresados del estampado antes de guardar.",
            "INVALID_CURSOR" or "BAD_REQUEST" or "INVALID_REQUEST" =>
                "Los parámetros de consulta de estampados no son válidos. Recarga el listado.",
            "THUMBNAIL_LINK_EXPIRED" =>
                "El enlace temporal de la miniatura venció. Recarga para solicitar uno nuevo.",
            "UPLOAD_BUSY" or "TOO_MANY_REQUESTS" or "RATE_LIMITED" =>
                "El servicio de carga está ocupado en este momento. Espera unos segundos antes de reintentar.",
            "UPLOAD_TIMEOUT" or "REQUEST_TIMEOUT" =>
                "El servicio de Personalización tardó demasiado en responder. Verifica el estado antes de reintentar.",
            "CONNECTION_FAILED" =>
                "No se pudo conectar con el servicio de Personalización. Revisa la red y la configuración HTTPS.",
            "INVALID_RESPONSE" =>
                "El servicio de Personalización devolvió una respuesta inesperada.",
            "PRINT_DATABASE_UNAVAILABLE" or "FILE_DATABASE_UNAVAILABLE" or "STORAGE_UNAVAILABLE"
                or "STORAGE_NOT_CONFIGURED" or "SERVICE_UNAVAILABLE" =>
                "El servicio de Personalización no está disponible temporalmente. Intenta más tarde.",
            _ => FallbackByStatus(error.Status, operation)
        };

        if (error.RetryAfter is { } delay)
        {
            message = $"{message} Espera al menos {Math.Ceiling(delay.TotalSeconds)} segundos.";
        }

        return message;
    }

    public static string FormatFieldError(string apiField) =>
        apiField.ToLowerInvariant() switch
        {
            "name" => "Nombre no válido (1 a 120 caracteres).",
            "description" => "La descripción no puede superar 2000 caracteres.",
            "surchargecents" => "Recargo no válido (monto igual o mayor a $0.00 MXN).",
            "expectedversion" => "La versión esperada no coincide con la vigente. Recarga el estampado.",
            "fileid" => "La imagen asociada no es válida o ya no está disponible.",
            _ => "Valor no válido."
        };

    private static string FallbackByStatus(int status, PrintsOperation operation) => status switch
    {
        400 => "Los parámetros de consulta de estampados no son válidos.",
        401 => "Tu sesión no es válida. Vuelve a iniciar sesión.",
        403 => "No tienes permisos de administrador para gestionar estampados.",
        404 => NotFoundMessage(operation),
        409 => operation == PrintsOperation.CreateVersion
            ? "Se publicó otra versión del estampado mientras trabajabas. Recarga el registro antes de continuar."
            : "La operación entra en conflicto con el estado actual del estampado o su archivo.",
        412 => "El estampado cambió desde que lo abriste. Recarga la versión actual antes de guardar.",
        413 => "La imagen supera el límite máximo permitido de 10 MB.",
        415 => "Formato de archivo no compatible. Usa únicamente imágenes PNG o JPEG.",
        422 => "Revisa los datos ingresados del estampado antes de guardar.",
        428 => "Falta la revisión vigente (If-Match) del estampado. Recarga el detalle e intenta de nuevo.",
        429 => "Demasiadas solicitudes en poco tiempo. Espera unos segundos antes de reintentar.",
        >= 500 => "El servicio de Personalización no está disponible temporalmente. Intenta más tarde.",
        _ => "No se pudo completar la operación de estampados. Vuelve a intentarlo."
    };

    private static string NotFoundMessage(PrintsOperation operation) => operation switch
    {
        PrintsOperation.ReadDetail or PrintsOperation.UpdatePrint or PrintsOperation.ListVersions
            or PrintsOperation.CreateVersion =>
            "El estampado solicitado no existe o ya no está disponible.",
        PrintsOperation.LoadThumbnail =>
            "No se encontró la miniatura de la versión seleccionada.",
        _ => "No se encontró el recurso solicitado en Estampados."
    };
}
