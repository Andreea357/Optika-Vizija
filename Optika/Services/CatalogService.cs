using Microsoft.EntityFrameworkCore;
using Optika.Data;
using Optika.Models;

namespace Optika.Services;

public class CatalogService
{
    private readonly IDbContextFactory<AppDbContext> dbFactory;

    public CatalogService(IDbContextFactory<AppDbContext> dbFactory)
    {
        this.dbFactory = dbFactory;
    }

    public async Task<List<Category>> GetCategoriesAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
    }

    public async Task<List<Product>> GetProductsAsync(string? categorySlug = null, string? search = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var query = ProductImage.SelectWithPublicImage(
            db.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Where(p => p.IsActive));

        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            query = query.Where(p => p.Category.Slug == categorySlug);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                (p.Description ?? string.Empty).ToLower().Contains(term) ||
                p.Category.Name.ToLower().Contains(term));
        }

        return await query.OrderBy(p => p.Name).ToListAsync();
    }

    public async Task<List<Product>> GetFeaturedAsync(int count = 4)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ProductImage.SelectWithPublicImage(
                db.Products
                    .AsNoTracking()
                    .Include(p => p.Category)
                    .Where(p => p.IsActive && p.Stock > 0))
            .OrderByDescending(p => p.Id)
            .Take(count)
            .ToListAsync();
    }

    public async Task<Product?> GetBySlugAsync(string slug)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ProductImage.SelectWithPublicImage(
                db.Products
                    .AsNoTracking()
                    .Include(p => p.Category)
                    .Where(p => p.Slug == slug && p.IsActive))
            .FirstOrDefaultAsync();
    }

    public async Task<Product?> GetByIdAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await ProductImage.SelectWithPublicImage(
                db.Products
                    .AsNoTracking()
                    .Include(p => p.Category)
                    .Where(p => p.Id == id))
            .FirstOrDefaultAsync();
    }
}
