namespace OnlineBookstore.Services;

public interface IProveedorMensajes
{
    Task SendMessageAsync(string recipient, string subject, string body, CancellationToken cancellationToken);
}

public abstract class FalloProveedorException(string mensaje, Exception? causa = null) : Exception(mensaje, causa);

public sealed class ProveedorNoDisponibleException(Exception? causa = null)
    : FalloProveedorException("The notification provider is unavailable.", causa);

public sealed class ProveedorRespuestaInvalidaException(Exception? causa = null)
    : FalloProveedorException("The provider returned an invalid response.", causa);

public sealed class ProveedorTiempoAgotadoException(Exception causa)
    : FalloProveedorException("The provider did not respond within the timeout.", causa);
