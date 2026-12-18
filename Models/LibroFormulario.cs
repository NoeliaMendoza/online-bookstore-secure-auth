using System.ComponentModel.DataAnnotations;

namespace OnlineBookstore.Models;

public class LibroFormulario
{
    [Required(ErrorMessage = "Enter the book title.")]
    [StringLength(200)]
    [Display(Name = "Title")]
    public string Titulo { get; set; } = "";

    [Required(ErrorMessage = "Enter the author name.")]
    [StringLength(150)]
    [Display(Name = "Author")]
    public string Autor { get; set; } = "";

    [Required(ErrorMessage = "Enter the price.")]
    [Display(Name = "Price")]
    [Range(typeof(decimal), "0", "99999999.99", ParseLimitsInInvariantCulture = true,
        ErrorMessage = "Enter a price between 0 and 99,999,999.99.")]
    public decimal? Precio { get; set; }
}

public sealed class LibroNuevoFormulario : LibroFormulario
{
    [Required(ErrorMessage = "Enter the initial stock.")]
    [Range(0, int.MaxValue, ErrorMessage = "Initial stock must be zero or greater.")]
    [Display(Name = "Initial stock")]
    public int? Stock { get; set; }

    [RegularExpression(@"\A(?:[0-9]{9}[0-9Xx]|[0-9]{13})\z",
        ErrorMessage = "Enter an ISBN-10 or ISBN-13 without spaces or hyphens.")]
    public string? Isbn { get; set; }
}
