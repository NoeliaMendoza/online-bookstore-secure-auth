using System.Net;
using System.Text.Json;
using OnlineBookstore.Services;

namespace OnlineBookstore.Infraestructura;

public sealed class ProveedorMensajesHttp(HttpClient cliente) : IProveedorMensajes
{
    public async Task SendMessageAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        try
        {
            using var respuesta = await cliente.PostAsJsonAsync("messages",
                new MensajeProveedor(recipient, subject, body), cancellationToken);
            if (respuesta.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                throw new ProveedorNoDisponibleException();
            }

            if (!respuesta.IsSuccessStatusCode ||
                !string.Equals(respuesta.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
            {
                throw new ProveedorRespuestaInvalidaException();
            }

            var confirmacion = await respuesta.Content.ReadFromJsonAsync<ConfirmacionProveedor>(cancellationToken);
            if (confirmacion?.Accepted != true)
            {
                throw new ProveedorRespuestaInvalidaException();
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // The HttpClient timeout expired. Client cancellation retains its original cause.
            throw new ProveedorTiempoAgotadoException(ex);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is
            HttpRequestError.InvalidResponse or HttpRequestError.ResponseEnded)
        {
            throw new ProveedorRespuestaInvalidaException(ex);
        }
        catch (HttpRequestException ex)
        {
            throw new ProveedorNoDisponibleException(ex);
        }
        catch (JsonException ex)
        {
            throw new ProveedorRespuestaInvalidaException(ex);
        }
    }
}

public sealed record MensajeProveedor(string Recipient, string Subject, string Body);
public sealed record ConfirmacionProveedor(bool Accepted);
