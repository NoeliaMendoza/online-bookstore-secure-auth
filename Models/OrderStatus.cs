namespace OnlineBookstore.Models;

public static class OrderStatus
{
    public static (string Label, string Tone) Describe(string status) => status.ToLowerInvariant() switch
    {
        "pendiente" or "pending" => ("Pending", "pending"),
        "pagado" or "paid" => ("Paid", "success"),
        "enviado" or "shipped" => ("Shipped", "info"),
        "cancelado" or "cancelled" or "canceled" => ("Cancelled", "danger"),
        _ => (status, "neutral")
    };
}
