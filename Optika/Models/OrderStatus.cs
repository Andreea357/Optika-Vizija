namespace Optika.Models;

public enum OrderStatus
{
    Nova,
    UPripremi,
    Poslato,
    Isporuceno,
    Otkazano,
    Odobreno
}

public static class OrderStatusExtensions
{
    public static string Label(this OrderStatus status) => status switch
    {
        OrderStatus.Nova => "Nova",
        OrderStatus.UPripremi => "U pripremi",
        OrderStatus.Poslato => "Poslato",
        OrderStatus.Isporuceno => "Isporučeno",
        OrderStatus.Otkazano => "Otkazano",
        OrderStatus.Odobreno => "Odobreno",
        _ => status.ToString()
    };

    public static string CssClass(this OrderStatus status) => status switch
    {
        OrderStatus.Nova => "status-nova",
        OrderStatus.UPripremi => "status-priprema",
        OrderStatus.Poslato => "status-poslato",
        OrderStatus.Isporuceno => "status-isporuceno",
        OrderStatus.Otkazano => "status-otkazano",
        OrderStatus.Odobreno => "status-odobreno",
        _ => "status-nova"
    };
}
