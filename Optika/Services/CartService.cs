using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Optika.Data;
using Optika.Models;
using System.Security.Claims;

namespace Optika.Services;

public class CartService
{
    private readonly IDbContextFactory<AppDbContext> dbFactory;
    private readonly AuthenticationStateProvider authState;

    public event Action? Changed;

    public CartService(IDbContextFactory<AppDbContext> dbFactory, AuthenticationStateProvider authState)
    {
        this.dbFactory = dbFactory;
        this.authState = authState;
    }

    private async Task<string?> GetUserIdAsync()
    {
        var state = await authState.GetAuthenticationStateAsync();
        return state.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    }

    public async Task<List<CartItem>> GetItemsAsync()
    {
        var userId = await GetUserIdAsync();
        if (userId is null)
        {
            return new List<CartItem>();
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.CartItems
            .AsNoTracking()
            .Include(c => c.Product)
            .ThenInclude(p => p.Category)
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.Id)
            .Select(c => new CartItem
            {
                Id = c.Id,
                UserId = c.UserId,
                ProductId = c.ProductId,
                Quantity = c.Quantity,
                Product = new Product
                {
                    Id = c.Product.Id,
                    Name = c.Product.Name,
                    Slug = c.Product.Slug,
                    Description = c.Product.Description,
                    Price = c.Product.Price,
                    ImageUrl = c.Product.ImageUrl != null && c.Product.ImageUrl.StartsWith("data:image/")
                        ? "/slike/artikal/" + c.Product.Id
                        : (c.Product.ImageUrl ?? ProductImage.Placeholder),
                    CategoryId = c.Product.CategoryId,
                    Category = c.Product.Category,
                    Stock = c.Product.Stock,
                    IsActive = c.Product.IsActive,
                    CreatedAt = c.Product.CreatedAt
                }
            })
            .ToListAsync();
    }

    public async Task<int> GetCountAsync()
    {
        var userId = await GetUserIdAsync();
        if (userId is null)
        {
            return 0;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.CartItems.Where(c => c.UserId == userId).SumAsync(c => c.Quantity);
    }

    public async Task<decimal> GetSubtotalAsync()
    {
        var items = await GetItemsAsync();
        return items.Sum(i => i.Product.Price * i.Quantity);
    }

    public async Task AddAsync(int productId, int quantity = 1)
    {
        var userId = await GetUserIdAsync();
        if (userId is null || quantity <= 0)
        {
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var product = await db.Products.FindAsync(productId);
        if (product is null || !product.IsActive || product.Stock <= 0)
        {
            return;
        }

        var item = await db.CartItems.FirstOrDefaultAsync(c => c.UserId == userId && c.ProductId == productId);
        if (item is null)
        {
            // Kreći sa 0 da bi se dodala tačno tražena količina (podrazumijevano 1).
            item = new CartItem { UserId = userId, ProductId = productId, Quantity = 0 };
            db.CartItems.Add(item);
        }

        item.Quantity = Math.Min(item.Quantity + quantity, Math.Max(product.Stock, 1));
        await db.SaveChangesAsync();
        Notify();
    }

    public async Task SetQuantityAsync(int cartItemId, int quantity)
    {
        var userId = await GetUserIdAsync();
        if (userId is null)
        {
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var item = await db.CartItems
            .Include(c => c.Product)
            .FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == userId);
        if (item is null)
        {
            return;
        }

        // Minus dugme nikad ne briše artikal; najmanja količina je 1.
        // Brisanje se radi samo preko RemoveAsync (dugme ✕).
        item.Quantity = Math.Min(Math.Max(quantity, 1), Math.Max(item.Product.Stock, 1));

        await db.SaveChangesAsync();
        Notify();
    }

    public async Task RemoveAsync(int cartItemId)
    {
        var userId = await GetUserIdAsync();
        if (userId is null)
        {
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var item = await db.CartItems.FirstOrDefaultAsync(c => c.Id == cartItemId && c.UserId == userId);
        if (item is null)
        {
            return;
        }

        db.CartItems.Remove(item);
        await db.SaveChangesAsync();
        Notify();
    }

    public async Task ClearAsync()
    {
        var userId = await GetUserIdAsync();
        if (userId is null)
        {
            return;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        var items = await db.CartItems.Where(c => c.UserId == userId).ToListAsync();
        db.CartItems.RemoveRange(items);
        await db.SaveChangesAsync();
        Notify();
    }

    private void Notify() => Changed?.Invoke();
}
