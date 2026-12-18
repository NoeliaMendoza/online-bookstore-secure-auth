namespace OnlineBookstore.Services;

public sealed class CircuitoNotificaciones(TimeProvider reloj, ILogger<CircuitoNotificaciones> logger)
{
    private const int Umbral = 3;
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(10);
    private readonly object bloqueo = new();
    private string estado = "CLOSED";
    private int fallos;
    private long generacion;
    private DateTimeOffset reintentarDesde;

    public string Estado
    {
        get { lock (bloqueo) { return estado; } }
    }

    public async Task EjecutarAsync(Func<Task> enviar)
    {
        long intento;
        // The single HALF-OPEN probe is reserved under the same lock.
        lock (bloqueo)
        {
            if (estado == "HALF-OPEN" || (estado == "OPEN" && reloj.GetUtcNow() < reintentarDesde))
            {
                logger.LogInformation("Circuit Breaker {Estado}: request blocked before contacting the provider", estado);
                throw new CircuitoAbiertoException(estado);
            }

            if (estado == "OPEN")
            {
                CambiarEstado("HALF-OPEN");
            }

            intento = generacion;
        }

        try
        {
            // The provider is called outside the lock to allow other requests.
            await enviar();
        }
        catch (FalloProveedorException)
        {
            lock (bloqueo)
            {
                // A response initiated before a state change cannot alter the current state.
                if (intento == generacion && (estado == "HALF-OPEN" || ++fallos >= Umbral))
                {
                    reintentarDesde = reloj.GetUtcNow() + Espera;
                    CambiarEstado("OPEN");
                }
            }

            throw;
        }
        catch
        {
            // A canceled or interrupted probe releases the slot without counting a provider failure.
            lock (bloqueo)
            {
                if (intento == generacion && estado == "HALF-OPEN")
                {
                    CambiarEstado("OPEN");
                }
            }

            throw;
        }

        lock (bloqueo)
        {
            if (intento == generacion)
            {
                // A successful delivery resets the consecutive failure count.
                fallos = 0;
                if (estado == "HALF-OPEN")
                {
                    CambiarEstado("CLOSED");
                }
            }
        }
    }

    private void CambiarEstado(string nuevoEstado)
    {
        logger.LogInformation("Circuit Breaker: {EstadoAnterior} → {EstadoNuevo}", estado, nuevoEstado);
        estado = nuevoEstado;
        generacion++;
    }
}

public sealed class CircuitoAbiertoException(string estado)
    : Exception($"Circuit Breaker {estado}: request blocked without contacting the provider.");
