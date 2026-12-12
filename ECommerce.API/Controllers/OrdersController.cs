
using System.Security.Claims;
using ECommerce.API.Data;
using ECommerce.API.Models;
using ECommerce.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public OrdersController(ApplicationDbContext context)
    {
        _context = context;
    }

    private int CurrentUserId =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private bool IsAdmin => User.IsInRole("Admin");

    // GET: api/Orders/mine
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine()
    {
        var orders = await _context.Orders
            .AsNoTracking()
            .Where(o => o.UserId == CurrentUserId)
            .OrderByDescending(o => o.OrderDate)
            .Select(o => new
            {
                o.OrderId,
                o.OrderNumber,
                o.OrderDate,
                o.TotalQuantity,
                o.SubTotal,
                o.DiscountAmount,
                o.ShippingAmount,
                o.TotalAmount,
                o.DeliveryType,
                o.Status
            })
            .ToListAsync();

        return Ok(orders);
    }

    // GET: api/Orders
    // Admin only
    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetAll()
    {
        var orders = await _context.Orders
            .AsNoTracking()
            .Select(o => new
            {
                o.OrderId,
                o.OrderNumber,
                o.UserId,
                CustomerName = o.User.FirstName + " " + o.User.LastName,
                o.OrderDate,
                o.TotalQuantity,
                o.SubTotal,
                o.DiscountAmount,
                o.ShippingAmount,
                o.TotalAmount,
                o.DeliveryType,
                o.Status,
                o.AssignedConfirmatriceId,
                AssignedConfirmatriceName = o.AssignedConfirmatrice == null
                    ? null
                    : o.AssignedConfirmatrice.FirstName + " " + o.AssignedConfirmatrice.LastName
            })
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync();

        return Ok(orders);
    }

    // GET: api/Orders/1
    // Admin can access all orders.
    // Client can access only their own orders.
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var query = _context.Orders
            .AsNoTracking()
            .Where(o => o.OrderId == id);

        if (!IsAdmin)
            query = query.Where(o => o.UserId == CurrentUserId);

        var order = await query
            .Select(o => new
            {
                o.OrderId,
                o.OrderNumber,
                o.UserId,
                o.OrderDate,
                o.TotalQuantity,
                o.SubTotal,
                o.DiscountAmount,
                o.ShippingAmount,
                o.TotalAmount,
                o.DeliveryType,
                o.ShippingAddress,
                o.ShippingCity,
                o.ShippingPostalCode,
                o.ShippingCountry,
                o.Status,
                o.Notes,

                Items = o.OrderItems.Select(i => new
                {
                    i.OrderItemId,
                    i.ProductId,
                    i.ProductName,
                    i.Sku,
                    i.Size,
                    i.Color,
                    i.OriginalPrice,
                    i.UnitPrice,
                    i.DiscountAmount,
                    i.Quantity,
                    i.TotalPrice
                }).ToList()
            })
            .FirstOrDefaultAsync();

        if (order == null)
            return NotFound(new { message = "Order not found." });

        return Ok(order);
    }

    // POST: api/Orders
    // Client creates an order from their own cart.
    [HttpPost]
    public async Task<IActionResult> Create(CreateOrderRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DeliveryType))
            return BadRequest(new
            {
                message = "Delivery type is required."
            });

        if (request.DeliveryType.Trim().Length > 20)
            return BadRequest(new
            {
                message = "Delivery type cannot exceed 20 characters."
            });

        var deliveryType = request.DeliveryType.Trim().ToUpperInvariant();
        if (deliveryType != "DELIVERY" && deliveryType != "PICKUP")
            return BadRequest(new
            {
                message = "Delivery type must be DELIVERY or PICKUP."
            });

        if (string.IsNullOrWhiteSpace(request.ShippingAddress))
            return BadRequest(new
            {
                message = "Shipping address is required."
            });

        if (request.ShippingAddress.Trim().Length > 500)
            return BadRequest(new
            {
                message = "Shipping address cannot exceed 500 characters."
            });

        if (string.IsNullOrWhiteSpace(request.ShippingCity))
            return BadRequest(new
            {
                message = "Shipping city is required."
            });

        if (request.ShippingCity.Trim().Length > 100)
            return BadRequest(new
            {
                message = "Shipping city cannot exceed 100 characters."
            });

        if (request.ShippingPostalCode?.Length > 20)
            return BadRequest(new
            {
                message = "Postal code cannot exceed 20 characters."
            });

        if (request.ShippingCountry?.Length > 100)
            return BadRequest(new
            {
                message = "Country cannot exceed 100 characters."
            });

        if (request.Notes?.Length > 500)
            return BadRequest(new
            {
                message = "Notes cannot exceed 500 characters."
            });

        var userId = CurrentUserId;
        var customerPhone = await _context.Users
            .Where(user => user.UserId == userId)
            .Select(user => user.Phone)
            .FirstOrDefaultAsync();
        var normalizedPhone = PhoneNumberNormalizer.NormalizeOrNull(customerPhone);
        if (normalizedPhone is not null &&
            await _context.BlacklistedContacts.AnyAsync(entry =>
                entry.IsActive && entry.NormalizedPhone == normalizedPhone))
        {
            return Conflict(new
            {
                message = "This phone number is blocked from placing new orders. Contact customer support if you believe this is an error."
            });
        }

        var cart = await _context.Carts
            .Include(c => c.CartItems)
            .ThenInclude(ci => ci.Product)
            .ThenInclude(product => product.Variants)
            .FirstOrDefaultAsync(c => c.UserId == userId);

        if (cart == null || !cart.CartItems.Any())
            return BadRequest(new
            {
                message = "Your cart is empty."
            });

        // Validate products and quantities.
        foreach (var item in cart.CartItems)
        {
            if (item.Quantity <= 0)
                return BadRequest(new
                {
                    message = "Invalid cart quantity."
                });

            if (!item.Product.IsFashionProduct)
                return BadRequest(new
                {
                    message = "One or more items in your cart are no longer available in this shop."
                });

            if (!item.Product.IsActive || !item.Product.IsAvailable)
            {
                return BadRequest(new
                {
                    message = "One or more items in your cart are unavailable."
                });
            }

            var variant = FindVariant(item.Product, item.Size, item.Color);
            if (item.Product.Variants.Count > 0 && variant == null)
                return BadRequest(new
                {
                    message = $"The selected size and color for {item.Product.Name} are unavailable."
                });

            if (item.Quantity > (variant?.Quantity ?? item.Product.Quantity))
            {
                return BadRequest(new
                {
                    message = $"Insufficient stock for {item.Product.Name}."
                });
            }
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            decimal subTotal = 0;
            int totalQuantity = 0;
            decimal discountAmount = 0;

            var order = new Order
            {
                UserId = userId,

                OrderNumber =
                    $"ORD-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}",

                OrderDate = DateTime.UtcNow,

                DeliveryType = request.DeliveryType.Trim(),
                ShippingAddress = request.ShippingAddress.Trim(),
                ShippingCity = request.ShippingCity.Trim(),
                ShippingPostalCode = request.ShippingPostalCode?.Trim(),
                ShippingCountry = request.ShippingCountry?.Trim(),
                Notes = request.Notes?.Trim(),

                Status = "PENDING",
                DiscountAmount = 0,
                ShippingAmount = 0
            };

            foreach (var cartItem in cart.CartItems)
            {
                var product = cartItem.Product;

                var originalPrice = product.OriginalPrice ?? product.Price;
                var unitPrice = product.Price;
                var totalPrice = unitPrice * cartItem.Quantity;
                var itemDiscount = Math.Max(0, originalPrice - unitPrice) * cartItem.Quantity;

                var orderItem = new OrderItem
                {
                    ProductId = product.ProductId,
                    ProductName = product.Name,
                    Sku = product.Sku,
                    Size = cartItem.Size,
                    Color = cartItem.Color,
                    OriginalPrice = product.OriginalPrice,
                    UnitPrice = unitPrice,
                    DiscountAmount = itemDiscount,
                    Quantity = cartItem.Quantity,
                    TotalPrice = totalPrice
                };

                order.OrderItems.Add(orderItem);

                subTotal += totalPrice;
                discountAmount += itemDiscount;
                totalQuantity += cartItem.Quantity;

                var variant = FindVariant(product, cartItem.Size, cartItem.Color);
                if (variant != null)
                    variant.Quantity -= cartItem.Quantity;

                product.Quantity -= cartItem.Quantity;
            }

            order.SubTotal = subTotal;
            order.TotalQuantity = totalQuantity;
            order.DiscountAmount = discountAmount;
            order.ShippingAmount =
                deliveryType == "DELIVERY" ? 30m : 0m;

            order.TotalAmount =
                order.SubTotal -
                order.DiscountAmount +
                order.ShippingAmount;

            // Save order and order items.
            _context.Orders.Add(order);

            // Remove cart items after successful order creation.
            _context.CartItems.RemoveRange(cart.CartItems);

            await _context.SaveChangesAsync();

            var paymentMethod = request.PaymentMethodId.HasValue
                ? await _context.PaymentMethods.FirstOrDefaultAsync(pm =>
                    pm.PaymentMethodId == request.PaymentMethodId.Value && pm.IsActive)
                : await _context.PaymentMethods.FirstOrDefaultAsync(pm =>
                    pm.IsActive &&
                    (pm.Code == "COD" || pm.Code == "CASH_ON_DELIVERY"));

            if (paymentMethod == null)
            {
                paymentMethod = new PaymentMethod
                {
                    Name = "Paiement à la livraison",
                    Code = "COD",
                    IsActive = true
                };
                _context.PaymentMethods.Add(paymentMethod);
                await _context.SaveChangesAsync();
            }

            _context.Payments.Add(new Payment
            {
                OrderId = order.OrderId,
                PaymentMethodId = paymentMethod.PaymentMethodId,
                Amount = order.TotalAmount,
                Status = "PENDING",
                CreatedAt = DateTime.UtcNow
            });

            _context.Shipments.Add(new Shipment
            {
                OrderId = order.OrderId,
                TrackingNumber = $"TRK-{order.OrderNumber[4..]}",
                Carrier = "Service de livraison",
                Status = "PREPARING"
            });

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return CreatedAtAction(
                nameof(GetById),
                new { id = order.OrderId },
                new
                {
                    message = "Order created successfully.",
                    order.OrderId,
                    order.OrderNumber,
                    order.TotalQuantity,
                    order.SubTotal,
                    order.TotalAmount,
                    order.Status
                }
            );
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private static ProductVariant? FindVariant(Product product, string? size, string? color) =>
        product.Variants.FirstOrDefault(variant =>
            string.Equals(variant.Size, size ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(variant.Color, color ?? string.Empty, StringComparison.OrdinalIgnoreCase));

    // PATCH: api/Orders/1/status
    // Admin changes order status.
    // Every change is automatically recorded in OrderStatusHistory.
    [HttpPatch("{id}/status")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateStatus(
        int id,
        UpdateOrderStatusRequest request)
    {
        var allowedStatuses = new[]
        {
            "PENDING",
            "CONFIRMED",
            "PAID",
            "PROCESSING",
            "SHIPPED",
            "DELIVERED",
            "CANCELLED",
            "NO_ANSWER",
            "CALLBACK"
        };

        var newStatus = request.Status?.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(newStatus) ||
            !allowedStatuses.Contains(newStatus))
        {
            return BadRequest(new
            {
                message = "Invalid order status."
            });
        }

        var order = await _context.Orders
            .Include(item => item.OrderItems)
            .ThenInclude(item => item.Product)
            .ThenInclude(product => product.Variants)
            .FirstOrDefaultAsync(o => o.OrderId == id);

        if (order == null)
            return NotFound(new
            {
                message = "Order not found."
            });

        var oldStatus = order.Status;

        // Avoid duplicate history records.
        if (oldStatus == newStatus)
        {
            return Ok(new
            {
                message = "Order already has this status.",
                order.OrderId,
                order.Status
            });
        }

        if (oldStatus == "CANCELLED")
            return Conflict(new { message = "A cancelled order cannot be reopened through this endpoint." });

        if (newStatus == "CANCELLED")
        {
            var cancellableStatuses = new[] { "PENDING", "CONFIRMED", "PAID", "PROCESSING", "NO_ANSWER", "CALLBACK" };
            if (!cancellableStatuses.Contains(oldStatus, StringComparer.OrdinalIgnoreCase))
                return Conflict(new { message = "This order can no longer be cancelled." });

            var stockError = InventoryStockService.RestoreOrderStock(order);
            if (stockError is not null)
                return Conflict(new { message = stockError });
        }

        // Update order status.
        order.Status = newStatus;

        // Automatically create history record.
        var history = new OrderStatusHistory
        {
            OrderId = order.OrderId,
            OldStatus = oldStatus,
            NewStatus = newStatus,
            ChangedByUserId = CurrentUserId,
            Comment = request.Comment?.Trim(),
            ChangedAt = DateTime.UtcNow
        };

        _context.OrderStatusHistories.Add(history);

        // Save order and history together.
        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Order status updated and history recorded.",
            order.OrderId,
            OldStatus = oldStatus,
            NewStatus = newStatus
        });
    }

    [HttpPatch("{id}/assignment")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AssignConfirmatrice(int id, UpdateOrderAssignmentRequest request)
    {
        var order = await _context.Orders.FirstOrDefaultAsync(item => item.OrderId == id);
        if (order == null)
            return NotFound(new { message = "Order not found." });

        if (request.ConfirmatriceId.HasValue)
        {
            var confirmatriceExists = await _context.Users.AnyAsync(user =>
                user.UserId == request.ConfirmatriceId.Value &&
                user.RoleId == 3 &&
                user.IsActive);

            if (!confirmatriceExists)
                return BadRequest(new { message = "Select an active confirmatrice." });
        }

        order.AssignedConfirmatriceId = request.ConfirmatriceId;
        await _context.SaveChangesAsync();

        return Ok(new
        {
            order.OrderId,
            order.AssignedConfirmatriceId,
            Message = request.ConfirmatriceId.HasValue
                ? "Order assigned successfully."
                : "Order assignment removed."
        });
    }

    // DELETE: api/Orders/1
    // Orders must not be physically deleted.
    [HttpDelete("{id}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var order = await _context.Orders
            .FirstOrDefaultAsync(o => o.OrderId == id);

        if (order == null)
            return NotFound(new
            {
                message = "Order not found."
            });

        return Conflict(new
        {
            message = "Orders cannot be deleted. Use the cancellation workflow instead."
        });
    }
}

// DTOs

public record CreateOrderRequest(
    string DeliveryType,
    string ShippingAddress,
    string ShippingCity,
    string? ShippingPostalCode,
    string? ShippingCountry,
    string? Notes,
    int? PaymentMethodId
);

public record UpdateOrderStatusRequest(
    string Status,
    string? Comment
);

public record UpdateOrderAssignmentRequest(int? ConfirmatriceId);
