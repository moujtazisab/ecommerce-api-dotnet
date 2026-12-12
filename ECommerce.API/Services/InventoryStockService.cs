using ECommerce.API.Models;

namespace ECommerce.API.Services;

public static class InventoryStockService
{
    public static string? RestoreOrderStock(Order order)
    {
        var productIncrements = new Dictionary<int, (Product Product, int Quantity)>();
        var variantIncrements = new Dictionary<int, (ProductVariant Variant, int Quantity)>();

        foreach (var item in order.OrderItems)
        {
            if (item.Quantity <= 0)
                return "The order contains an invalid item quantity.";

            var product = item.Product;
            var productIncrement = productIncrements.GetValueOrDefault(product.ProductId);
            var productQuantity = productIncrement.Quantity;
            if (productQuantity > int.MaxValue - item.Quantity)
                return "Restoring this order would exceed the product stock limit.";

            productIncrements[product.ProductId] = (product, productQuantity + item.Quantity);

            if (product.Variants.Count == 0)
                continue;

            var variant = product.Variants.FirstOrDefault(candidate =>
                string.Equals(candidate.Size, item.Size ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(candidate.Color, item.Color ?? string.Empty, StringComparison.OrdinalIgnoreCase));
            if (variant is null)
                return $"The original size/color variant for {item.ProductName} no longer exists.";

            var variantIncrement = variantIncrements.GetValueOrDefault(variant.ProductVariantId);
            if (variantIncrement.Quantity > int.MaxValue - item.Quantity)
                return "Restoring this order would exceed the variant stock limit.";

            variantIncrements[variant.ProductVariantId] = (variant, variantIncrement.Quantity + item.Quantity);
        }

        if (productIncrements.Values.Any(increment =>
                increment.Product.Quantity > int.MaxValue - increment.Quantity))
        {
            return "Restoring this order would exceed the product stock limit.";
        }

        if (variantIncrements.Values.Any(increment =>
                increment.Variant.Quantity > int.MaxValue - increment.Quantity))
        {
            return "Restoring this order would exceed the variant stock limit.";
        }

        foreach (var increment in productIncrements.Values)
            increment.Product.Quantity += increment.Quantity;

        foreach (var increment in variantIncrements.Values)
            increment.Variant.Quantity += increment.Quantity;

        return null;
    }
}
