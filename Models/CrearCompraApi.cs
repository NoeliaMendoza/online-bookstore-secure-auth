using System.ComponentModel.DataAnnotations;

namespace OnlineBookstore.Models;

/// <summary>Data required to register a purchase through the API.</summary>
public sealed class CrearCompraApi
{
    [Required(ErrorMessage = "Enter the customer.")]
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = "The customer ID must be greater than zero.")]
    public long? ClienteId { get; init; }

    [Required(ErrorMessage = "Enter the book.")]
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = "The book ID must be greater than zero.")]
    public long? LibroId { get; init; }

    [Required(ErrorMessage = "Enter the quantity.")]
    [Range(1, int.MaxValue, ErrorMessage = "Quantity must be greater than zero.")]
    public int? Cantidad { get; init; }

    public bool SimularFallo { get; init; }
}
