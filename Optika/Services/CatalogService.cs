using Microsoft.EntityFrameworkCore;
using Optika.Data;
using Optika.Models;

namespace Optika.Services;

public class CatalogService
{
    private readonly AppDbContext db;

    public CatalogService(AppDbContext db)
    {
        this.db = db;
    }

    public Task<List<Category>> GetCategoriesAsync()
        => db.Categories.OrderBy(c => c.Name).ToListAsync();

    public async Task<List<Product>> GetProductsAsync(string? categorySlug = null, string? search = null)
    {
        var query = db.Products
            .Include(p => p.Category)
            .Where(p => p.IsActive)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            query = query.Where(p => p.Category.Slug == categorySlug);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                p.Description.ToLower().Contains(term) ||
                p.Category.Name.ToLower().Contains(term));
        }

        return await query.OrderBy(p => p.Name).ToListAsync();
    }

    public Task<List<Product>> GetFeaturedAsync(int count = 4)
        => db.Products
            .Include(p => p.Category)
            .Where(p => p.IsActive && p.Stock > 0)
            .OrderByDescending(p => p.Id)
            .Take(count)
            .ToListAsync();

    public Task<Product?> GetBySlugAsync(string slug)
        => db.Products
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Slug == slug && p.IsActive);

    public Task<Product?> GetByIdAsync(int id)
        => db.Products.Include(p => p.Category).FirstOrDefaultAsync(p => p.Id == id);
}
