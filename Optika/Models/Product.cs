using System.ComponentModel.DataAnnotations;

namespace Optika.Models;

public class Product
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Unesite naziv artikla.")]
    public string Name { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    // Opis nije obavezan pri dodavanju artikla.
    public string Description { get; set; } = string.Empty;

    [Range(0.01, 10000, ErrorMessage = "Cijena mora biti veća od 0.")]
    public decimal Price { get; set; }

    public string ImageUrl { get; set; } = "/slike/proizvod.svg";

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    [Range(0, 10000, ErrorMessage = "Količina ne može biti negativna.")]
    public int Stock { get; set; } = 10;

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
