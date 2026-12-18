namespace OnlineBookstore.Services;

public sealed class ProveedorMensajesSimulado(ILogger<ProveedorMensajesSimulado> logger) : IProveedorMensajes
{
    private volatile bool fallando;

    public bool Fallando
    {
        get => fallando;
        set => fallando = value;
    }

    public Task SendMessageAsync(string recipient, string subject, string body, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (fallando)
        {
            logger.LogWarning("Simulated provider: delivery failed for {Destinatario}", recipient);
            throw new ProveedorNoDisponibleException();
        }

        logger.LogInformation(
            "Simulated provider received recipient {Destinatario}, subject {Asunto}, and message {Mensaje}",
            recipient, subject, body);
        return Task.CompletedTask;
    }
}
