using Microsoft.EntityFrameworkCore;
using Optika.Data;
using Optika.Models;

namespace Optika.Services;

public class OrderService
{
    private readonly AppDbContext db;
    private readonly CartService cart;
    private readonly IConfiguration configuration;

    public OrderService(AppDbContext db, CartService cart, IConfiguration configuration)
    {
        this.db = db;
        this.cart = cart;
        this.configuration = configuration;
    }

    public decimal ShippingCost => configuration.GetValue<decimal>("Shipping:Cost", 10m);

    public async Task<Order> PlaceOrderAsync(
        ApplicationUser user,
        string fullName,
        string phone,
        string city,
        string address,
        string? note)
    {
        var items = await cart.GetItemsAsync();
        if (items.Count == 0)
        {
            throw new InvalidOperationException("Korpa je prazna.");
        }

        var order = new Order
        {
            OrderNumber = GenerateOrderNumber(),
            UserId = user.Id,
            CreatedAt = DateTime.UtcNow,
            Status = OrderStatus.Nova,
            Subtotal = items.Sum(i => i.Product.Price * i.Quantity),
            ShippingCost = ShippingCost,
            FullName = fullName.Trim(),
            Email = user.Email ?? string.Empty,
            Phone = phone.Trim(),
            City = city.Trim(),
            Address = address.Trim(),
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()
        };

        foreach (var item in items)
        {
            order.Items.Add(new OrderItem
            {
                ProductId = item.ProductId,
                ProductName = item.Product.Name,
                UnitPrice = item.Product.Price,
                Quantity = item.Quantity
            });

            item.Product.Stock = Math.Max(0, item.Product.Stock - item.Quantity);
        }

        db.Orders.Add(order);
        await cart.ClearAsync();
        await db.SaveChangesAsync();
        return order;
    }

    public Task<List<Order>> GetUserOrdersAsync(string userId)
        => db.Orders
            .Include(o => o.Items)
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.Id)
            .ToListAsync();

    public Task<List<Order>> GetAllOrdersAsync(OrderStatus? status = null)
    {
        var query = db.Orders.Include(o => o.Items).Include(o => o.User).AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        return query.OrderByDescending(o => o.Id).ToListAsync();
    }

    public Task<Order?> GetOrderAsync(int id)
        => db.Orders
            .Include(o => o.Items)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == id);

    public async Task UpdateStatusAsync(int id, OrderStatus status)
    {
        var order = await db.Orders.FindAsync(id);
        if (order is null)
        {
            return;
        }

        order.Status = status;
        await db.SaveChangesAsync();
    }

    public Task<int> CountNewOrdersAsync()
        => db.Orders.CountAsync(o => o.Status == OrderStatus.Nova);

    private static string GenerateOrderNumber()
        => $"VZ-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
}
