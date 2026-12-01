namespace Optika.Services;

public sealed record NewOrderNotification(
    int OrderId,
    string OrderNumber,
    string CustomerName,
    decimal Total);

/// <summary>
/// Singleton koji prosleđuje obavještenje o novoj porudžbini svim otvorenim admin sesijama.
/// Blazor Server circuit-i imaju svoje scoped servise, pa signal mora ići kroz singleton.
/// </summary>
public sealed class OrderNotificationService
{
    public event Action<NewOrderNotification>? NewOrder;

    public event Action? OrdersChanged;

    public void Notify(NewOrderNotification notification)
        => NewOrder?.Invoke(notification);

    public void NotifyOrderChanged()
        => OrdersChanged?.Invoke();
}
