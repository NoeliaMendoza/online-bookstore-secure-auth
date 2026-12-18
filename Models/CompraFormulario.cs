using System.ComponentModel.DataAnnotations;

namespace OnlineBookstore.Models;

public sealed class CompraFormulario
{
    [Required(ErrorMessage = "Select a customer.")]
    [Display(Name = "Customer")]
    public long? ClienteId { get; set; }

    [Required(ErrorMessage = "Select a book.")]
    [Display(Name = "Book")]
    public long? LibroId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Quantity must be greater than zero.")]
    [Display(Name = "Quantity")]
    public int Cantidad { get; set; } = 1;

    public bool SimularFallo { get; set; }
}
