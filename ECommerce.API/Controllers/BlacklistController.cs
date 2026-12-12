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
public sealed class BlacklistController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public BlacklistController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        if (!User.IsInRole("Admin"))
        {
            var user = await GetCurrentConfirmatriceAsync();
            if (user is null)
                return Forbid();

            var permissions = ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions);
            if (!permissions.Contains(ConfirmatricePermissionCatalog.Blacklist, StringComparer.Ordinal))
                return Forbid();
        }

        var entries = await _context.BlacklistedContacts
            .AsNoTracking()
            .OrderByDescending(entry => entry.CreatedAt)
            .Select(entry => new
            {
                entry.BlacklistedContactId,
                entry.PhoneNumber,
                entry.CustomerName,
                entry.Reason,
                entry.IsActive,
                entry.CreatedAt,
                entry.UpdatedAt
            })
            .ToListAsync();

        return Ok(entries);
    }

    [HttpPost]
    public async Task<IActionResult> Create(BlacklistContactRequest request)
    {
        var isAdmin = User.IsInRole("Admin");
        if (!isAdmin)
        {
            var user = await GetCurrentConfirmatriceAsync();
            if (user is null)
                return Forbid();

            var permissions = ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions);
            if (!permissions.Contains(ConfirmatricePermissionCatalog.Blacklist, StringComparer.Ordinal))
                return Forbid();
        }

        var validation = ValidateRequest(request, out var normalizedPhone, out var error);
        if (!validation)
            return BadRequest(new { message = error });

        if (await _context.BlacklistedContacts.AnyAsync(entry =>
                entry.NormalizedPhone == normalizedPhone))
        {
            return Conflict(new { message = "This phone number is already on the blacklist." });
        }

        var entry = new BlacklistedContact
        {
            PhoneNumber = request.PhoneNumber.Trim(),
            NormalizedPhone = normalizedPhone,
            CustomerName = request.CustomerName?.Trim(),
            Reason = request.Reason.Trim(),
            IsActive = isAdmin ? request.IsActive : true,
            CreatedByUserId = CurrentUserId,
            CreatedAt = DateTime.UtcNow
        };

        _context.BlacklistedContacts.Add(entry);
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetAll), new { id = entry.BlacklistedContactId }, new
        {
            entry.BlacklistedContactId,
            entry.PhoneNumber,
            entry.CustomerName,
            entry.Reason,
            entry.IsActive,
            entry.CreatedAt
        });
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(int id, BlacklistContactRequest request)
    {
        var entry = await _context.BlacklistedContacts
            .FirstOrDefaultAsync(item => item.BlacklistedContactId == id);
        if (entry is null)
            return NotFound(new { message = "Blacklist entry not found." });

        if (!ValidateRequest(request, out var normalizedPhone, out var error))
            return BadRequest(new { message = error });

        if (await _context.BlacklistedContacts.AnyAsync(item =>
                item.BlacklistedContactId != id &&
                item.NormalizedPhone == normalizedPhone))
        {
            return Conflict(new { message = "This phone number is already on the blacklist." });
        }

        entry.PhoneNumber = request.PhoneNumber.Trim();
        entry.NormalizedPhone = normalizedPhone;
        entry.CustomerName = request.CustomerName?.Trim();
        entry.Reason = request.Reason.Trim();
        entry.IsActive = request.IsActive;
        entry.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Deactivate(int id)
    {
        var entry = await _context.BlacklistedContacts
            .FirstOrDefaultAsync(item => item.BlacklistedContactId == id);
        if (entry is null)
            return NotFound(new { message = "Blacklist entry not found." });

        entry.IsActive = false;
        entry.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    private int CurrentUserId =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private async Task<User?> GetCurrentConfirmatriceAsync()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return null;

        return await _context.Users.FirstOrDefaultAsync(user =>
            user.UserId == userId &&
            user.RoleId == 3 &&
            user.IsActive);
    }

    private static bool ValidateRequest(
        BlacklistContactRequest request,
        out string normalizedPhone,
        out string error)
    {
        normalizedPhone = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(request.PhoneNumber) ||
            request.PhoneNumber.Length > 30 ||
            !PhoneNumberNormalizer.TryNormalize(request.PhoneNumber, out normalizedPhone))
        {
            error = "Enter a valid phone number in international format.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
        {
            error = "A reason of up to 500 characters is required.";
            return false;
        }

        if (request.CustomerName?.Length > 150)
        {
            error = "Customer name cannot exceed 150 characters.";
            return false;
        }

        return true;
    }
}

public sealed record BlacklistContactRequest(
    string PhoneNumber,
    string? CustomerName,
    string Reason,
    bool IsActive);
