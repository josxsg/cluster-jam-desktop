using ClusterJAM.Desktop.Business.Errors;

namespace ClusterJAM.Desktop.App.ViewModels.Catalog;

public enum CatalogOperation
{
    General,
    CreateProduct,
    EditProduct,
    CreateVariant,
    EditVariant,
    CreateColor,
    EditColor,
    CreateType,
    EditType,
    AdjustInventory,
    UploadPhoto,
    RetirePhoto
}

public static class CatalogErrorMessages
{
    public static string For(ApiException error, CatalogOperation operation = CatalogOperation.General)
    {
        var message = error.Code switch
        {
            "SESSION_IDLE_TIMEOUT" => "Tu sesión se cerró por inactividad. Vuelve a iniciar sesión.",
            "SESSION_EXPIRED" or "UNAUTHORIZED" or "INVALID_ACCESS_TOKEN" or "INVALID_REFRESH_TOKEN" =>
                "Tu sesión terminó. Vuelve a iniciar sesión.",
            "ADMIN_ROLE_REQUIRED" or "FORBIDDEN" or "INVALID_APP_ROLE" =>
                "No tienes permisos de administrador para realizar esta operación.",
            "NOT_FOUND" => NotFoundMessage(operation),
            "CONFLICT" => ConflictMessage(operation),
            "PRECONDITION_FAILED" =>
                "Este registro fue modificado desde que lo abriste. Recarga la versión actual antes de guardar.",
            "PRECONDITION_REQUIRED" =>
                "Falta la revisión vigente (If-Match) del registro. Recarga el elemento e intenta de nuevo.",
            "PAYLOAD_TOO_LARGE" or "REQUEST_BODY_TOO_LARGE" =>
                "La imagen supera el límite máximo permitido de 10 MB.",
            "UNSUPPORTED_MEDIA_TYPE" =>
                "Formato de archivo no compatible. Usa únicamente imágenes PNG o JPEG.",
            "UNPROCESSABLE_ENTITY" or "VALIDATION_ERROR" =>
                operation == CatalogOperation.UploadPhoto
                    ? "La imagen no cumple el formato o dimensiones permitidas (PNG/JPEG, máx. 8192 px por lado y 16 MP)."
                    : "Revisa los campos marcados en el formulario.",
            "TOO_MANY_REQUESTS" or "RATE_LIMITED" =>
                "Demasiadas operaciones en poco tiempo. Espera unos segundos antes de volver a intentar.",
            "REQUEST_TIMEOUT" =>
                "El servidor tardó demasiado en responder. Verifica el estado antes de reintentar.",
            "CONNECTION_FAILED" =>
                "No se pudo conectar con el servicio de Catálogo. Revisa la red y la configuración HTTPS.",
            "INVALID_RESPONSE" =>
                "El servicio de Catálogo devolvió una respuesta inesperada.",
            "SERVICE_UNAVAILABLE" =>
                operation == CatalogOperation.UploadPhoto
                    ? "El almacenamiento de fotos está ocupado o no disponible temporalmente. Intenta de nuevo."
                    : "El servicio de Catálogo no está disponible temporalmente. Intenta más tarde.",
            "BAD_REQUEST" or "INVALID_REQUEST" =>
                "La solicitud no pudo procesarse por el servidor.",
            _ => error.Status switch
            {
                401 => "Tu sesión no es válida. Vuelve a iniciar sesión.",
                403 => "No tienes permisos de administrador para realizar esta operación.",
                404 => NotFoundMessage(operation),
                409 => ConflictMessage(operation),
                412 => "Este registro fue modificado desde que lo abriste. Recarga la versión actual antes de guardar.",
                413 => "La imagen supera el límite máximo permitido de 10 MB.",
                415 => "Formato de archivo no compatible. Usa únicamente imágenes PNG o JPEG.",
                422 => "Revisa los campos marcados en el formulario.",
                428 => "Falta la revisión vigente (If-Match) del registro. Recarga el elemento e intenta de nuevo.",
                429 => "Demasiadas operaciones en poco tiempo. Espera unos segundos antes de volver a intentar.",
                >= 500 => "El servicio de Catálogo no está disponible temporalmente. Intenta más tarde.",
                _ => "No se pudo completar la operación en Catálogo. Vuelve a intentarlo."
            }
        };

        if (error.RetryAfter is { } delay)
        {
            message = $"{message} Espera al menos {Math.Ceiling(delay.TotalSeconds)} segundos.";
        }

        return message;
    }

    // Keep the validation callback signature; raw server details must never become UI messages.
    public static string FormatFieldError(string apiField, string serverDetail) =>
        apiField.ToLowerInvariant() switch
        {
            "typeid" => "Selecciona un tipo de producto válido.",
            "name" => "El nombre no es válido (máx. 120 caracteres sin caracteres de control).",
            "description" => "La descripción no es válida (máx. 2000 caracteres sin caracteres de control).",
            "status" => "El estado seleccionado no es válido.",
            "sizeid" => "Selecciona una talla válida.",
            "colorid" => "Selecciona un color válido.",
            "sku" => "El SKU no cumple el formato permitido (A-Z, 0-9, _, ., -, máx. 60).",
            "basepricecents" => "El precio debe estar entre $0.01 y $100,000.00 MXN.",
            "quantitydelta" => "El ajuste debe ser un entero distinto de cero entre -1,000,000 y 1,000,000.",
            "reason" => "Escribe un motivo válido (máx. 200 caracteres sin caracteres de control).",
            "hex" => "El color debe usar formato hexadecimal #RRGGBB (ejemplo: #FF5733).",
            _ => "Valor no válido."
        };

    public static string FormatReferenceFieldError(string apiField, string serverDetail) =>
        apiField.ToLowerInvariant() switch
        {
            "name" => "El nombre no es válido (máx. 40 caracteres sin caracteres de control).",
            "hex" => "El color debe usar formato hexadecimal #RRGGBB (ejemplo: #FF5733).",
            _ => FormatFieldError(apiField, serverDetail)
        };

    private static string NotFoundMessage(CatalogOperation operation) => operation switch
    {
        CatalogOperation.EditProduct => "El producto ya no existe en el catálogo.",
        CatalogOperation.CreateVariant or CatalogOperation.EditVariant => "El producto o la variante ya no existen.",
        CatalogOperation.EditColor => "El color ya no existe en el catálogo.",
        CatalogOperation.EditType => "El tipo de prenda ya no existe en el catálogo.",
        CatalogOperation.AdjustInventory => "La variante de inventario ya no existe.",
        CatalogOperation.UploadPhoto or CatalogOperation.RetirePhoto =>
            "No se encontró el recurso o la fotografía solicitada.",
        _ => "El recurso solicitado no se encontró en Catálogo."
    };

    private static string ConflictMessage(CatalogOperation operation) => operation switch
    {
        CatalogOperation.CreateVariant =>
            "Ya existe una variante con ese SKU o con la misma combinación de talla y color.",
        CatalogOperation.CreateColor or CatalogOperation.EditColor =>
            "Ya existe un color registrado con ese nombre.",
        CatalogOperation.CreateType or CatalogOperation.EditType =>
            "Ya existe un tipo de prenda registrado con ese nombre.",
        CatalogOperation.EditProduct or CatalogOperation.EditVariant =>
            "Transición de estado no permitida: un registro publicado o retirado no puede regresar a borrador.",
        CatalogOperation.AdjustInventory =>
            "No se pudo aplicar el ajuste: el stock físico no puede ser menor al stock reservado o la operación entró en conflicto.",
        _ => "La operación entra en conflicto con el estado actual del recurso."
    };
}
