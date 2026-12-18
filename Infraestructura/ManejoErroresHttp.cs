using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Npgsql;
using OnlineBookstore.Models;
using OnlineBookstore.Services;

namespace OnlineBookstore.Infraestructura;

/// <summary>Maps system failures to public responses and records diagnostics.</summary>
public sealed class ManejoErroresHttp(RequestDelegate next, ILogger<ManejoErroresHttp> logger)
{
    public const string PoliticaLimiteCompras = "limite-compras";

    /// <summary>Returns 400 with invalid field information while withholding internal details.</summary>
    public static IActionResult RespuestaValidacion(ActionContext contexto)
    {
        var errores = new Dictionary<string, string[]>();
        foreach (var (clave, entrada) in contexto.ModelState)
        {
            if (entrada.Errors.Count == 0)
            {
                continue;
            }

            var campo = clave.StartsWith('$') ? clave.TrimStart('$', '.') : clave;
            campo = string.IsNullOrWhiteSpace(campo) ? "cuerpo" : JsonNamingPolicy.CamelCase.ConvertName(campo);
            errores[campo] = entrada.Errors
                .Select(error => error.Exception is null && !string.IsNullOrWhiteSpace(error.ErrorMessage)
                    && !clave.StartsWith('$')
                    ? error.ErrorMessage
                    : "The value has an invalid format.")
                .Select(UiText.Translate)
                .Distinct()
                .ToArray();
        }

        var http = contexto.HttpContext;
        var error = new Error(400, "VALIDATION_ERROR", "Review the request fields.");
        var logger = http.RequestServices.GetRequiredService<ILogger<ManejoErroresHttp>>();
        Registrar(logger, http, error);
        logger.LogWarning("Invalid fields in request {RequestId}: {Campos}",
            http.TraceIdentifier, string.Join(", ", errores.Keys));
        http.Response.Headers.CacheControl = "no-store";
        return new BadRequestObjectResult(new
        {
            status = error.Status,
            code = error.Code,
            message = UiText.Translate(error.Message),
            requestId = http.TraceIdentifier,
            errors = errores
        });
    }

    public async Task InvokeAsync(HttpContext contexto)
    {
        try
        {
            await next(contexto);
        }
        catch (OperationCanceledException) when (contexto.RequestAborted.IsCancellationRequested)
        {
            // The client closed the connection and can no longer receive the response.
        }
        catch (Exception ex) when (!contexto.Response.HasStarted)
        {
            var error = Clasificar(ex);
            Registrar(logger, contexto, error, ex);
            contexto.Response.Clear();
            if (EsApi(contexto))
            {
                await EscribirJsonAsync(contexto, error);
                return;
            }

            var view = new ViewResult
            {
                ViewName = "~/Views/Shared/Error.cshtml",
                StatusCode = error.Status,
                ViewData = new ViewDataDictionary<ErrorViewModel>(
                    contexto.RequestServices.GetRequiredService<IModelMetadataProvider>(), new ModelStateDictionary())
                {
                    Model = new ErrorViewModel { StatusCode = error.Status, Message = UiText.Translate(error.Message), RequestId = contexto.TraceIdentifier }
                }
            };
            await view.ExecuteResultAsync(new ActionContext(contexto, contexto.GetRouteData(), new ActionDescriptor()));
        }
    }

    public static async Task ResponderEstadoApiAsync(HttpContext contexto)
    {
        if (!EsApi(contexto))
        {
            return;
        }

        var estado = contexto.Response.StatusCode;
        var secureApi = contexto.Request.Path.StartsWithSegments("/api/secure");
        var error = estado switch
        {
            400 => new Error(400, "VALIDATION_ERROR", "Review the request fields."),
            401 => new Error(401, "AUTHENTICATION_REQUIRED", secureApi ? "Present a valid access token." : "Provide a valid credential."),
            403 => new Error(403, "ACCESS_DENIED", secureApi ? "The access token lacks the required permission." : "Your credential does not grant permission for this resource."),
            404 => new Error(404, "RESOURCE_NOT_FOUND", "The requested resource does not exist."),
            405 => new Error(405, "METHOD_NOT_ALLOWED", "The HTTP method is not allowed for this resource."),
            415 => new Error(415, "UNSUPPORTED_MEDIA_TYPE", "Send the request with Content-Type application/json."),
            429 => new Error(429, "RATE_LIMIT_EXCEEDED", "The request rate limit has been exceeded. Try again later."),
            _ => new Error(estado, $"HTTP_{estado}", "The request could not be processed.")
        };
        var logger = contexto.RequestServices.GetRequiredService<ILogger<ManejoErroresHttp>>();
        Registrar(logger, contexto, error);
        await EscribirJsonAsync(contexto, error);
    }

    private static Error Clasificar(Exception ex) => ex switch
    {
        CompraRechazadaException compra => compra.Motivo switch
        {
            MotivoRechazoCompra.CantidadInvalida => new(400, "VALIDATION_ERROR", "Quantity must be greater than zero."),
            MotivoRechazoCompra.ClienteInexistente => new(404, "CUSTOMER_NOT_FOUND", "The selected customer does not exist."),
            MotivoRechazoCompra.LibroInexistente => new(404, "BOOK_NOT_FOUND", "The selected book does not exist."),
            MotivoRechazoCompra.LibroInactivo => new(409, "BOOK_UNAVAILABLE", "The book is unavailable for purchase."),
            MotivoRechazoCompra.StockInsuficiente => new(409, "INSUFFICIENT_STOCK", "The book has insufficient stock."),
            MotivoRechazoCompra.FalloSimulado => new(500, "TRANSACTION_ROLLED_BACK", "The purchase was rolled back before confirmation."),
            _ => new(500, "INTERNAL_ERROR", "An internal error occurred while processing the request.")
        },
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
            or PostgresErrorCodes.CheckViolation } =>
            new(409, "PERSISTENCE_CONFLICT", "The operation conflicts with stored data."),
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected } =>
            new(409, "CONCURRENT_WRITE_CONFLICT", "Another operation modified the data concurrently."),
        ProveedorRespuestaInvalidaException =>
            new(502, "INVALID_PROVIDER_RESPONSE", "The notification provider returned an invalid response."),
        ProveedorTiempoAgotadoException =>
            new(504, "PROVIDER_TIMEOUT", "The notification provider did not respond in time."),
        ProveedorNoDisponibleException =>
            new(503, "PROVIDER_UNAVAILABLE", "The notification provider is temporarily unavailable."),
        CircuitoAbiertoException =>
            new(503, "CIRCUIT_OPEN", "Provider calls are temporarily suspended."),
        ReversionCompraNoConfirmadaException =>
            new(503, "TRANSACTION_ROLLBACK_UNVERIFIED", "The purchase result could not be verified."),
        PostgresException { SqlState: PostgresErrorCodes.AdminShutdown or PostgresErrorCodes.CrashShutdown
            or PostgresErrorCodes.CannotConnectNow } =>
            new(503, "DATABASE_UNAVAILABLE", "The database is temporarily unavailable."),
        NpgsqlException { IsTransient: true } =>
            new(503, "DATABASE_UNAVAILABLE", "The database is temporarily unavailable."),
        _ => new(500, "INTERNAL_ERROR", "An internal error occurred while processing the request.")
    };

    private static bool EsApi(HttpContext contexto) => contexto.Request.Path.StartsWithSegments("/api");

    private static Task EscribirJsonAsync(HttpContext contexto, Error error)
    {
        contexto.Response.StatusCode = error.Status;
        contexto.Response.Headers.CacheControl = "no-store";
        return contexto.Response.WriteAsJsonAsync(new
        {
            status = error.Status,
            code = error.Code,
            message = UiText.Translate(error.Message),
            requestId = contexto.TraceIdentifier
        }, contexto.RequestAborted);
    }

    private static void Registrar(ILogger logger, HttpContext contexto, Error error, Exception? ex = null)
    {
        var postgres = ex as PostgresException;
        var rechazo = ex as CompraRechazadaException;
        logger.Log(error.Status >= 500 ? LogLevel.Error : LogLevel.Warning,
            error.Code == "INTERNAL_ERROR" ? ex : null,
            "HTTP error {Status} {Code} for {Metodo} {Ruta} at {FechaUtc:O}. " +
            "RequestId {RequestId}. Type {TipoError}, SQLSTATE {SqlState}, constraint {Restriccion}, order {PedidoId}",
            error.Status, error.Code, contexto.Request.Method, contexto.Request.Path, DateTimeOffset.UtcNow,
            contexto.TraceIdentifier, ex?.GetType().Name, postgres?.SqlState, postgres?.ConstraintName, rechazo?.PedidoId);
    }

    private sealed record Error(int Status, string Code, string Message);
}
