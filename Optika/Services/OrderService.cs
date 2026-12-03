using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Optika.Data;
using Optika.Models;

namespace Optika.Services;

public class OrderService
{
    private readonly IDbContextFactory<AppDbContext> dbFactory;
    private readonly CartService cart;
    private readonly IConfiguration configuration;
    private readonly OrderNotificationService notifications;
    private readonly ILogger<OrderService> logger;

    public OrderService(
        IDbContextFactory<AppDbContext> dbFactory,
        CartService cart,
        IConfiguration configuration,
        OrderNotificationService notifications,
        ILogger<OrderService> logger)
    {
        this.dbFactory = dbFactory;
        this.cart = cart;
        this.configuration = configuration;
        this.notifications = notifications;
        this.logger = logger;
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

        await using var db = await dbFactory.CreateDbContextAsync();

        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var products = await db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);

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

            if (products.TryGetValue(item.ProductId, out var product))
            {
                product.Stock = Math.Max(0, product.Stock - item.Quantity);
            }
        }

        db.Orders.Add(order);
        await db.SaveChangesAsync();
        await cart.ClearAsync();

        NotifyAdmin(order);
        return order;
    }

    public async Task<List<Order>> GetUserOrdersAsync(string userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.Id)
            .ToListAsync();
    }

    public async Task<List<Order>> GetAllOrdersAsync(OrderStatus? status = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var query = db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.User)
            .AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        return await query.OrderByDescending(o => o.Id).ToListAsync();
    }

    public async Task<Order?> GetOrderAsync(int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == id);
    }

    public async Task UpdateStatusAsync(int id, OrderStatus status)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var order = await db.Orders.FindAsync(id);
        if (order is null)
        {
            return;
        }

        order.Status = status;
        await db.SaveChangesAsync();
        notifications.NotifyOrderChanged();
    }

    public async Task<int> CountNewOrdersAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Orders.CountAsync(o => o.Status == OrderStatus.Nova);
    }

    private void NotifyAdmin(Order order)
    {
        try
        {
            notifications.Notify(new NewOrderNotification(
                order.Id,
                order.OrderNumber,
                order.FullName,
                order.Total));
        }
        catch (Exception ex)
        {
            // Obavještenje ne smije poništiti već sačuvanu porudžbinu.
            logger.LogWarning(ex, "Ne mogu da obavijestim admina o porudžbini {OrderNumber}", order.OrderNumber);
        }
    }

    private static string GenerateOrderNumber()
        => $"VZ-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
}
