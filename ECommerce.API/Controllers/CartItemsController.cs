
using System.Security.Claims;
using ECommerce.API.Data;
using ECommerce.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CartItemsController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public CartItemsController(ApplicationDbContext context)
    {
        _context = context;
    }

    private int CurrentUserId =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private bool IsAdmin => User.IsInRole("Admin");

    // GET: api/CartItems
    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetAll()
    {
        var items = await _context.CartItems
            .AsNoTracking()
            .Select(ci => new
            {
                ci.CartItemId,
                ci.CartId,
                ci.ProductId,
                ci.Size,
                ci.Color,
                ci.Quantity,
                ci.Cart.UserId,
                ProductName = ci.Product.Name,
                ProductPrice = ci.Product.Price
            })
            .ToListAsync();

        return Ok(items);
    }

    // GET: api/CartItems/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var query = _context.CartItems
            .AsNoTracking()
            .Where(ci => ci.CartItemId == id);

        if (!IsAdmin)
            query = query.Where(ci => ci.Cart.UserId == CurrentUserId);

        var item = await query
            .Select(ci => new
            {
                ci.CartItemId,
                ci.CartId,
                ci.ProductId,
                ci.Size,
                ci.Color,
                ci.Quantity,
                ProductName = ci.Product.Name,
                ProductPrice = ci.Product.Price,
                ProductImage = ci.Product.ImageUrl
            })
            .FirstOrDefaultAsync();

        if (item == null)
            return NotFound(new { message = "Cart item not found." });

        return Ok(item);
    }

    // POST: api/CartItems
    [HttpPost]
    public async Task<IActionResult> Create(CreateCartItemRequest request)
    {
        if (request.Quantity <= 0)
            return BadRequest(new { message = "Quantity must be greater than zero." });

        var cart = await _context.Carts
            .FirstOrDefaultAsync(c => c.CartId == request.CartId);

        if (cart == null)
            return NotFound(new { message = "Cart not found." });

        if (!IsAdmin && cart.UserId != CurrentUserId)
            return Forbid();

        var product = await _context.Products
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.ProductId == request.ProductId);

        if (product == null || !product.IsActive || !product.IsAvailable || !product.IsFashionProduct)
            return NotFound(new { message = "Product not found or unavailable." });

        var size = NormalizeSelection(request.Size);
        var color = NormalizeSelection(request.Color);
        var selectionError = ValidateSelection(product, size, color);
        if (selectionError != null)
            return BadRequest(new { message = selectionError });

        var selectedVariant = FindVariant(product, size, color);
        if (product.Variants.Count > 0 && selectedVariant == null)
            return BadRequest(new { message = "This size and color combination is unavailable." });

        var availableStock = selectedVariant?.Quantity ?? product.Quantity;
        if (request.Quantity > availableStock)
            return BadRequest(new { message = "Insufficient stock." });

        var existingItem = await _context.CartItems
            .FirstOrDefaultAsync(ci =>
                ci.CartId == request.CartId &&
                ci.ProductId == request.ProductId &&
                ci.Size == size &&
                ci.Color == color);

        if (existingItem != null)
        {
            var newQuantity = existingItem.Quantity + request.Quantity;

            if (newQuantity > availableStock)
                return BadRequest(new { message = "Insufficient stock." });

            existingItem.Quantity = newQuantity;
        }
        else
        {
            var cartItem = new CartItem
            {
                CartId = request.CartId,
                ProductId = request.ProductId,
                Size = size,
                Color = color,
                Quantity = request.Quantity
            };

            _context.CartItems.Add(cartItem);
        }

        await _context.SaveChangesAsync();

        return Ok(new { message = "Product added to cart successfully." });
    }

    // PUT: api/CartItems/1
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateCartItemRequest request)
    {
        if (request.Quantity <= 0)
            return BadRequest(new { message = "Quantity must be greater than zero." });

        var query = _context.CartItems
            .Include(ci => ci.Product)
            .ThenInclude(product => product.Variants)
            .Where(ci => ci.CartItemId == id);

        if (!IsAdmin)
            query = query.Where(ci => ci.Cart.UserId == CurrentUserId);

        var item = await query.FirstOrDefaultAsync();

        if (item == null)
            return NotFound(new { message = "Cart item not found." });

        var product = item.Product;

        if (product == null || !product.IsActive || !product.IsAvailable || !product.IsFashionProduct)
            return BadRequest(new { message = "Product is unavailable." });

        var selectedVariant = FindVariant(product, item.Size, item.Color);
        if (product.Variants.Count > 0 && selectedVariant == null)
            return BadRequest(new { message = "This size and color combination is unavailable." });

        if (request.Quantity > (selectedVariant?.Quantity ?? product.Quantity))
            return BadRequest(new { message = "Insufficient stock." });

        item.Quantity = request.Quantity;

        await _context.SaveChangesAsync();

        return NoContent();
    }

    // DELETE: api/CartItems/1
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var query = _context.CartItems
            .Where(ci => ci.CartItemId == id);

        if (!IsAdmin)
            query = query.Where(ci => ci.Cart.UserId == CurrentUserId);

        var item = await query.FirstOrDefaultAsync();

        if (item == null)
            return NotFound(new { message = "Cart item not found." });

        _context.CartItems.Remove(item);
        await _context.SaveChangesAsync();

        return NoContent();
    }

    private static ProductVariant? FindVariant(Product product, string? size, string? color) =>
        product.Variants.FirstOrDefault(variant =>
            string.Equals(variant.Size, size ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(variant.Color, color ?? string.Empty, StringComparison.OrdinalIgnoreCase));

    private static string? ValidateSelection(Product product, string? size, string? color)
    {
        var sizes = product.Sizes?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        var colors = product.Colors?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Split('|', 2)[0].Trim())
            .ToArray() ?? [];

        if (sizes.Length > 0 &&
            (string.IsNullOrWhiteSpace(size) || !sizes.Contains(size, StringComparer.OrdinalIgnoreCase)))
            return "Choose a valid size.";

        if (colors.Length > 0 &&
            (string.IsNullOrWhiteSpace(color) || !colors.Contains(color, StringComparer.OrdinalIgnoreCase)))
            return "Choose a valid color.";

        return null;
    }

    private static string? NormalizeSelection(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public record CreateCartItemRequest(
    int CartId,
    int ProductId,
    int Quantity,
    string? Size = null,
    string? Color = null
);

public record UpdateCartItemRequest(int Quantity);
