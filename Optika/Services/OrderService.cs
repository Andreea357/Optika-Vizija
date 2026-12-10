using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Optika.Data;
using Optika.Models;
using System.Globalization;
using System.Text;

namespace Optika.Services;

public class OrderService
{
    private readonly IDbContextFactory<AppDbContext> dbFactory;
    private readonly CartService cart;
    private readonly IConfiguration configuration;
    private readonly OrderNotificationService notifications;
    private readonly IAppEmailSender emailSender;
    private readonly ILogger<OrderService> logger;

    public OrderService(
        IDbContextFactory<AppDbContext> dbFactory,
        CartService cart,
        IConfiguration configuration,
        OrderNotificationService notifications,
        IAppEmailSender emailSender,
        ILogger<OrderService> logger)
    {
        this.dbFactory = dbFactory;
        this.cart = cart;
        this.configuration = configuration;
        this.notifications = notifications;
        this.emailSender = emailSender;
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
        await SendOrderCreatedEmailsAsync(order);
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
        var order = await db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id);
        if (order is null)
        {
            return;
        }

        var previousStatus = order.Status;
        if (previousStatus == status)
        {
            return;
        }

        order.Status = status;
        await db.SaveChangesAsync();
        notifications.NotifyOrderChanged();

        // Kupac dobija email kada porudžbina bude odobrena.
        if (status == OrderStatus.Odobreno && previousStatus != OrderStatus.Odobreno)
        {
            await SendOrderApprovedEmailAsync(order);
        }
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

    private async Task SendOrderCreatedEmailsAsync(Order order)
    {
        var storeEmail = GetStoreNotificationEmail();

        try
        {
            if (!string.IsNullOrWhiteSpace(storeEmail))
            {
                var adminSubject = $"Nova porudžbina {order.OrderNumber} - Optika Vizija";
                var adminBody = BuildOrderEmailBody(
                    title: "Primljena je nova porudžbina.",
                    intro: "Kupac je upravo poslao porudžbinu preko web shopa.",
                    order: order,
                    includeCustomerNote: true);
                await emailSender.SendAsync(storeEmail, adminSubject, adminBody);
            }
            else
            {
                logger.LogWarning("Email za obavještenje optike nije poslan: nije podešen Orders:NotificationEmail ni Admin:Email.");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ne mogu da pošaljem email optici za porudžbinu {OrderNumber}", order.OrderNumber);
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(order.Email))
            {
                var customerSubject = $"Potvrda porudžbine {order.OrderNumber} - Optika Vizija";
                var customerBody = BuildOrderEmailBody(
                    title: "Vaša porudžbina je uspješno primljena.",
                    intro: "Hvala na porudžbini. Optika Vizija će vas kontaktirati radi potvrde i dostave.",
                    order: order,
                    includeCustomerNote: false);
                await emailSender.SendAsync(order.Email, customerSubject, customerBody);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ne mogu da pošaljem email kupcu za porudžbinu {OrderNumber}", order.OrderNumber);
        }
    }

    private async Task SendOrderApprovedEmailAsync(Order order)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(order.Email))
            {
                logger.LogWarning("Email o odobrenju nije poslan: porudžbina {OrderNumber} nema email kupca.", order.OrderNumber);
                return;
            }

            var subject = $"Porudžbina {order.OrderNumber} je odobrena - Optika Vizija";
            var body = BuildOrderEmailBody(
                title: "Vaša porudžbina je odobrena.",
                intro: "Vaša porudžbina je pregledana i odobrena. Uskoro ćemo vas kontaktirati oko dostave.",
                order: order,
                includeCustomerNote: false);
            await emailSender.SendAsync(order.Email, subject, body);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ne mogu da pošaljem email kupcu o odobrenju porudžbine {OrderNumber}", order.OrderNumber);
        }
    }

    private string GetStoreNotificationEmail()
    {
        var configured = configuration["Orders:NotificationEmail"]
            ?? configuration["Admin:NotificationEmail"]
            ?? configuration["Admin:Email"];

        return configured?.Trim() ?? string.Empty;
    }

    private static string BuildOrderEmailBody(string title, string intro, Order order, bool includeCustomerNote)
    {
        var culture = CultureInfo.GetCultureInfo("bs-Latn-BA");
        var sb = new StringBuilder();
        sb.AppendLine(title);
        sb.AppendLine();
        sb.AppendLine(intro);
        sb.AppendLine();
        sb.AppendLine($"Broj porudžbine: {order.OrderNumber}");
        sb.AppendLine($"Datum: {order.CreatedAt.ToLocalTime():dd.MM.yyyy. HH:mm}");
        sb.AppendLine($"Status: {order.Status.Label()}");
        sb.AppendLine();
        sb.AppendLine("Kupac:");
        sb.AppendLine($"- Ime i prezime: {order.FullName}");
        sb.AppendLine($"- Email: {order.Email}");
        sb.AppendLine($"- Telefon: {order.Phone}");
        sb.AppendLine($"- Grad: {order.City}");
        sb.AppendLine($"- Adresa: {order.Address}");
        if (includeCustomerNote && !string.IsNullOrWhiteSpace(order.Note))
        {
            sb.AppendLine($"- Napomena: {order.Note}");
        }

        sb.AppendLine();
        sb.AppendLine("Artikli:");
        foreach (var item in order.Items)
        {
            var lineTotal = (item.UnitPrice * item.Quantity).ToString("0.00", culture);
            var unitPrice = item.UnitPrice.ToString("0.00", culture);
            sb.AppendLine($"- {item.ProductName} x{item.Quantity} ({unitPrice} KM) = {lineTotal} KM");
        }

        sb.AppendLine();
        sb.AppendLine($"Međuzbir: {order.Subtotal.ToString("0.00", culture)} KM");
        sb.AppendLine($"Dostava: {order.ShippingCost.ToString("0.00", culture)} KM");
        sb.AppendLine($"Ukupno: {order.Total.ToString("0.00", culture)} KM");
        sb.AppendLine("Plaćanje: pouzećem");
        sb.AppendLine();
        sb.AppendLine("Optika Vizija");
        sb.AppendLine("Telefon: +387 66 452 596");
        return sb.ToString();
    }

    private static string GenerateOrderNumber()
        => $"VZ-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(1000, 9999)}";
}
