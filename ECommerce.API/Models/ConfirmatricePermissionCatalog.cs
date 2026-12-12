using System.Text.Json;

namespace ECommerce.API.Models;

public static class ConfirmatricePermissionCatalog
{
    public const string Dashboard = "dashboard";
    public const string Orders = "orders";
    public const string Pending = "pending";
    public const string Confirmed = "confirmed";
    public const string Cancelled = "cancelled";
    public const string Callbacks = "callbacks";
    public const string Performance = "performance";
    public const string Notifications = "notifications";
    public const string Profile = "profile";
    public const string Inventory = "inventory";
    public const string Blacklist = "blacklist";
    public const string WhatsApp = "whatsapp";

    private static readonly string[] Allowed =
    [
        Dashboard,
        Orders,
        Pending,
        Confirmed,
        Cancelled,
        Callbacks,
        Performance,
        Notifications,
        Profile,
        Inventory,
        Blacklist,
        WhatsApp
    ];

    private static readonly string[] Defaults =
    [
        Dashboard,
        Orders,
        Pending,
        Confirmed,
        Cancelled,
        Callbacks,
        Performance,
        Notifications,
        Profile
    ];

    public static IReadOnlyList<string> All => Allowed;

    public static IReadOnlyList<string> Default => Defaults;

    public static bool IsAllowed(string permission) =>
        Allowed.Contains(permission, StringComparer.Ordinal);

    public static IReadOnlyList<string> Read(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Defaults;

        try
        {
            return (JsonSerializer.Deserialize<string[]>(value) ?? [])
                .Where(IsAllowed)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Serialize(IEnumerable<string> permissions) =>
        JsonSerializer.Serialize(permissions);
}
