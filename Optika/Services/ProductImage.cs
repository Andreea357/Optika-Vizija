using Optika.Models;

namespace Optika.Services;

/// <summary>
/// Slike artikala se čuvaju u bazi kao data URL u postojećoj koloni ImageUrl.
/// Time uploadovi preživljavaju redeploy bez filesystem volumena.
/// </summary>
public static class ProductImage
{
    public const string Placeholder = "/slike/proizvod.svg";
    public const int MaxBytes = 2_000_000;

    private static readonly string[] AllowedContentTypes =
    {
        "image/png", "image/jpeg", "image/webp", "image/svg+xml"
    };

    public static bool IsStored(string? imageUrl) =>
        !string.IsNullOrWhiteSpace(imageUrl) &&
        imageUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) &&
        imageUrl.Contains(";base64,", StringComparison.OrdinalIgnoreCase);

    public static string Url(Product? product)
    {
        var imageUrl = product?.ImageUrl;
        if (IsStored(imageUrl))
        {
            return $"/slike/artikal/{product!.Id}";
        }

        return string.IsNullOrWhiteSpace(imageUrl) ? Placeholder : imageUrl!;
    }

    public static string ToDataUrl(string contentType, byte[] bytes) =>
        $"data:{contentType};base64,{Convert.ToBase64String(bytes)}";

    public static string? NormalizeContentType(string? contentType, string extension)
    {
        if (!string.IsNullOrWhiteSpace(contentType) && AllowedContentTypes.Contains(contentType))
        {
            return contentType;
        }

        return extension.ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".svg" => "image/svg+xml",
            _ => null
        };
    }

    public static bool TryParseDataUrl(string? value, out string contentType, out byte[] bytes)
    {
        contentType = string.Empty;
        bytes = Array.Empty<byte>();

        if (!IsStored(value))
        {
            return false;
        }

        var marker = value!.IndexOf(";base64,", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            return false;
        }

        contentType = value[5..marker];
        if (!AllowedContentTypes.Contains(contentType))
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(value[(marker + ";base64,".Length)..]);
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// Ne vraća base64 u listama: umjesto njega stavlja javni endpoint koji
    /// dočita samo traženu sliku iz baze.
    /// </summary>
    public static IQueryable<Product> SelectWithPublicImage(IQueryable<Product> query) =>
        query.Select(p => new Product
        {
            Id = p.Id,
            Name = p.Name,
            Slug = p.Slug,
            Description = p.Description,
            Price = p.Price,
            ImageUrl = p.ImageUrl != null && p.ImageUrl.StartsWith("data:image/")
                ? "/slike/artikal/" + p.Id
                : (p.ImageUrl ?? Placeholder),
            CategoryId = p.CategoryId,
            Category = p.Category,
            Stock = p.Stock,
            IsActive = p.IsActive,
            CreatedAt = p.CreatedAt
        });
}
