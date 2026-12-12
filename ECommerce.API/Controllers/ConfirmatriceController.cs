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
[Authorize(Roles = "Confirmatrice")]
public class ConfirmatriceController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public ConfirmatriceController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet("permissions")]
    public async Task<IActionResult> GetPermissions()
    {
        var user = await GetCurrentConfirmatriceAsync();
        if (user is null)
            return Unauthorized();

        return Ok(new { permissions = ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions) });
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary([FromQuery] string view = ConfirmatricePermissionCatalog.Dashboard)
    {
        if (view is not (ConfirmatricePermissionCatalog.Dashboard or ConfirmatricePermissionCatalog.Performance))
            return BadRequest(new { message = "Choose a valid summary view." });

        var user = await GetCurrentConfirmatriceAsync();
        if (user is null)
            return Unauthorized();

        var permissions = ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions);
        if (!permissions.Contains(view, StringComparer.Ordinal))
            return Forbid();

        var statuses = await _context.Orders
            .AsNoTracking()
            .Where(order => order.AssignedConfirmatriceId == user.UserId)
            .Select(order => order.Status)
            .ToListAsync();

        var summary = new
        {
            AssignedOrders = statuses.Count,
            PendingOrders = CountStatus(statuses, "PENDING"),
            ConfirmedOrders = CountStatus(statuses, "CONFIRMED"),
            CancelledOrders = CountStatus(statuses, "CANCELLED"),
            NoAnswerOrders = CountStatus(statuses, "NO_ANSWER"),
            CallbackOrders = CountStatus(statuses, "CALLBACK"),
            OtherOrders = statuses.Count - CountStatus(statuses, "PENDING") -
                CountStatus(statuses, "CONFIRMED") - CountStatus(statuses, "CANCELLED") -
                CountStatus(statuses, "NO_ANSWER") - CountStatus(statuses, "CALLBACK")
        };

        return Ok(new
        {
            summary.AssignedOrders,
            summary.PendingOrders,
            summary.ConfirmedOrders,
            summary.CancelledOrders,
            summary.NoAnswerOrders,
            summary.CallbackOrders,
            summary.OtherOrders,
            ConfirmationRate = summary.AssignedOrders == 0
                ? 0
                : (int)Math.Round((double)summary.ConfirmedOrders / summary.AssignedOrders * 100)
        });
    }

    [HttpGet("orders")]
    public async Task<IActionResult> GetAssignedOrders([FromQuery] string view = ConfirmatricePermissionCatalog.Orders)
    {
        var requiredPermission = view switch
        {
            ConfirmatricePermissionCatalog.Orders => ConfirmatricePermissionCatalog.Orders,
            ConfirmatricePermissionCatalog.Pending => ConfirmatricePermissionCatalog.Pending,
            ConfirmatricePermissionCatalog.Confirmed => ConfirmatricePermissionCatalog.Confirmed,
            ConfirmatricePermissionCatalog.Cancelled => ConfirmatricePermissionCatalog.Cancelled,
            ConfirmatricePermissionCatalog.Callbacks => ConfirmatricePermissionCatalog.Callbacks,
            _ => null
        };

        if (requiredPermission is null)
            return BadRequest(new { message = "Choose a valid orders view." });

        var user = await GetCurrentConfirmatriceAsync();
        if (user is null)
            return Unauthorized();

        var permissions = ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions);
        if (!permissions.Contains(requiredPermission, StringComparer.Ordinal))
            return Forbid();

        var query = _context.Orders
            .AsNoTracking()
            .Where(order => order.AssignedConfirmatriceId == user.UserId);

        query = view switch
        {
            ConfirmatricePermissionCatalog.Pending => query.Where(order =>
                order.Status == "PENDING" || order.Status == "NO_ANSWER"),
            ConfirmatricePermissionCatalog.Confirmed => query.Where(order => order.Status == "CONFIRMED"),
            ConfirmatricePermissionCatalog.Cancelled => query.Where(order => order.Status == "CANCELLED"),
            ConfirmatricePermissionCatalog.Callbacks => query.Where(order =>
                order.Status == "CALLBACK" || order.CallbackAt != null),
            _ => query
        };

        var orders = await query
            .OrderByDescending(order => order.OrderDate)
            .Select(order => new
            {
                order.OrderId,
                order.OrderNumber,
                order.OrderDate,
                order.Status,
                order.TotalAmount,
                order.CallbackAt,
                order.ConfirmationNotes,
                CustomerName = order.User.FirstName + " " + order.User.LastName,
                CustomerPhone = order.User.Phone,
                order.ShippingAddress,
                order.ShippingCity,
                Items = order.OrderItems.Select(item => new
                {
                    item.OrderItemId,
                    item.ProductName,
                    ProductImage = item.Product.ImageUrl,
                    item.Size,
                    item.Color,
                    item.Quantity,
                    item.UnitPrice
                }).ToList()
            })
            .Take(100)
            .ToListAsync();

        var normalizedPhones = orders
            .Select(order => PhoneNumberNormalizer.NormalizeOrNull(order.CustomerPhone))
            .Where(phone => phone is not null)
            .Distinct()
            .ToArray();
        var blacklistEntries = normalizedPhones.Length == 0
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await _context.BlacklistedContacts
                .AsNoTracking()
                .Where(entry => entry.IsActive && normalizedPhones.Contains(entry.NormalizedPhone))
                .Select(entry => new { entry.NormalizedPhone, entry.Reason })
                .ToDictionaryAsync(entry => entry.NormalizedPhone, entry => entry.Reason);

        return Ok(orders.Select(order =>
        {
            var phone = PhoneNumberNormalizer.NormalizeOrNull(order.CustomerPhone);
            string? blacklistReason = null;
            var isBlacklisted = phone is not null && blacklistEntries.TryGetValue(phone, out blacklistReason);
            return new
            {
                order.OrderId,
                order.OrderNumber,
                order.OrderDate,
                order.Status,
                order.TotalAmount,
                order.CallbackAt,
                order.ConfirmationNotes,
                order.CustomerName,
                order.CustomerPhone,
                order.ShippingAddress,
                order.ShippingCity,
                IsBlacklisted = isBlacklisted,
                BlacklistReason = isBlacklisted ? blacklistReason : null,
                order.Items
            };
        }));
    }

    [HttpPatch("orders/{id:int}/status")]
    public async Task<IActionResult> UpdateAssignedOrder(int id, UpdateConfirmationRequest request)
    {
        var status = request.Status?.Trim().ToUpperInvariant();
        var allowedStatuses = new[] { "PENDING", "CONFIRMED", "CANCELLED", "NO_ANSWER", "CALLBACK" };
        if (status is null || !allowedStatuses.Contains(status))
            return BadRequest(new { message = "Choose a valid confirmation status." });

        if (request.Notes?.Length > 500)
            return BadRequest(new { message = "Confirmation notes cannot exceed 500 characters." });

        if (status == "CALLBACK" && request.CallbackAt is null)
            return BadRequest(new { message = "Choose a callback date and time." });

        var user = await GetCurrentConfirmatriceAsync();
        if (user is null)
            return Unauthorized();

        var permissions = ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions);
        var canUpdateOrders = permissions.Contains(ConfirmatricePermissionCatalog.Orders, StringComparer.Ordinal) ||
            permissions.Contains(ConfirmatricePermissionCatalog.Pending, StringComparer.Ordinal);
        var canUpdateCallbacks = permissions.Contains(ConfirmatricePermissionCatalog.Callbacks, StringComparer.Ordinal);
        if (!canUpdateOrders && !(status == "CALLBACK" && canUpdateCallbacks))
            return Forbid();

        var order = await _context.Orders
            .Include(item => item.OrderItems)
            .ThenInclude(item => item.Product)
            .ThenInclude(product => product.Variants)
            .Include(item => item.User)
            .FirstOrDefaultAsync(item =>
                item.OrderId == id &&
                item.AssignedConfirmatriceId == user.UserId);
        if (order is null)
            return NotFound(new { message = "Assigned order not found." });

        if (!canUpdateOrders && order.Status != "CALLBACK")
            return Forbid();

        var previousStatus = order.Status;
        var confirmationStatuses = new[] { "PENDING", "CONFIRMED", "CANCELLED", "NO_ANSWER", "CALLBACK" };
        if (!confirmationStatuses.Contains(previousStatus, StringComparer.OrdinalIgnoreCase))
            return Conflict(new { message = "Only confirmation-stage orders can be updated by confirmatrices." });

        if (string.Equals(previousStatus, "CANCELLED", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            return Conflict(new { message = "A cancelled order cannot be reopened by a confirmatrice." });

        var normalizedPhone = PhoneNumberNormalizer.NormalizeOrNull(order.User.Phone);
        if (status == "CONFIRMED" &&
            !string.Equals(previousStatus, "CONFIRMED", StringComparison.OrdinalIgnoreCase) &&
            normalizedPhone is not null &&
            await _context.BlacklistedContacts.AnyAsync(entry =>
                entry.IsActive && entry.NormalizedPhone == normalizedPhone))
        {
            return Conflict(new { message = "This customer is on the active blacklist. Contact an administrator before confirming the order." });
        }

        if (status == "CANCELLED" &&
            !string.Equals(previousStatus, "CANCELLED", StringComparison.OrdinalIgnoreCase))
        {
            var stockError = InventoryStockService.RestoreOrderStock(order);
            if (stockError is not null)
                return Conflict(new { message = stockError });
        }

        order.Status = status;
        order.CallbackAt = status == "CALLBACK" ? request.CallbackAt : null;
        order.ConfirmationNotes = request.Notes?.Trim();

        if (!string.Equals(previousStatus, status, StringComparison.OrdinalIgnoreCase))
        {
            _context.OrderStatusHistories.Add(new OrderStatusHistory
            {
                OrderId = order.OrderId,
                OldStatus = previousStatus,
                NewStatus = status,
                ChangedByUserId = user.UserId,
                Comment = order.ConfirmationNotes,
                ChangedAt = DateTime.UtcNow
            });
        }

        await _context.SaveChangesAsync();
        return Ok(new { order.OrderId, order.Status, order.CallbackAt, order.ConfirmationNotes });
    }

    private async Task<User?> GetCurrentConfirmatriceAsync()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return null;

        return await _context.Users.FirstOrDefaultAsync(user =>
            user.UserId == userId &&
            user.RoleId == 3 &&
            user.IsActive);
    }

    private static int CountStatus(IEnumerable<string> statuses, string status) =>
        statuses.Count(value => string.Equals(value, status, StringComparison.OrdinalIgnoreCase));
}

public sealed record UpdateConfirmationRequest(string Status, string? Notes, DateTime? CallbackAt);
