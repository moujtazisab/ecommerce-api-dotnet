
﻿using System.Security.Claims;
using ECommerce.API.Data;
using ECommerce.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProductsController : ControllerBase
{
    private static readonly HashSet<string> FashionCategoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Women",
        "Men",
        "Shoes",
        "Bags",
        "Accessories",
        "Collections"
    };

    private readonly ApplicationDbContext _context;

    public ProductsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET: api/Products
    // Public catalog
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetAllProducts()
    {
        var products = await _context.Products
            .AsNoTracking()
            .Where(p => p.IsActive && p.IsAvailable && p.IsFashionProduct)
            .Select(p => new
            {
                p.ProductId,
                p.Name,
                p.Description,
                p.Brand,
                p.Sku,
                p.Price,
                p.OriginalPrice,
                p.Quantity,
                p.MinStockThreshold,
                p.ImageUrl,
                p.Colors,
                p.Sizes,
                p.Material,
                p.Fit,
                p.CareInstructions,
                p.SizeGuide,
                p.Specifications,
                p.IsFashionProduct,
                p.IsAvailable,
                Variants = p.Variants.Select(v => new
                {
                    v.Size,
                    v.Color,
                    v.Quantity
                }).ToList(),
                p.SubCategoryId,
                SubCategoryName = p.SubCategory.Name,
                CategoryName = p.SubCategory.Category.Name,
                p.SupplierId,
                p.DiscountId,
                p.CreatedAt
            })
            .ToListAsync();

        return Ok(products);
    }

    // GET: api/Products/5
    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetProductById(int id)
    {
        var product = await _context.Products
            .AsNoTracking()
            .Where(p => p.ProductId == id && p.IsActive && p.IsAvailable && p.IsFashionProduct)
            .Select(p => new
            {
                p.ProductId,
                p.Name,
                p.Description,
                p.Brand,
                p.Sku,
                p.Price,
                p.OriginalPrice,
                p.Quantity,
                p.MinStockThreshold,
                p.ImageUrl,
                p.Colors,
                p.Sizes,
                p.Material,
                p.Fit,
                p.CareInstructions,
                p.SizeGuide,
                p.Specifications,
                p.IsFashionProduct,
                p.IsAvailable,
                Variants = p.Variants.Select(v => new
                {
                    v.Size,
                    v.Color,
                    v.Quantity
                }).ToList(),
                p.SubCategoryId,
                SubCategoryName = p.SubCategory.Name,
                CategoryName = p.SubCategory.Category.Name,
                p.SupplierId,
                p.DiscountId,
                p.CreatedAt
            })
            .FirstOrDefaultAsync();

        if (product == null)
            return NotFound(new { message = "Product not found." });

        return Ok(product);
    }

    // GET: api/Products/admin/all
    // Admin: all products, including inactive products
    [Authorize(Roles = "Admin")]
    [HttpGet("admin/all")]
    public async Task<IActionResult> GetAllProductsForAdmin()
    {
        var products = await _context.Products
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                p.ProductId,
                p.Name,
                p.Description,
                p.Brand,
                p.Sku,
                p.Price,
                p.OriginalPrice,
                p.Quantity,
                p.MinStockThreshold,
                p.ImageUrl,
                p.Colors,
                p.Sizes,
                p.Material,
                p.Fit,
                p.CareInstructions,
                p.SizeGuide,
                p.Specifications,
                p.IsFashionProduct,
                Variants = p.Variants.Select(v => new
                {
                    v.Size,
                    v.Color,
                    v.Quantity
                }).ToList(),
                p.SubCategoryId,
                p.SupplierId,
                p.DiscountId,
                p.IsActive,
                p.IsAvailable,
                p.CreatedAt,
                p.UpdatedAt
            })
            .ToListAsync();

        return Ok(products);
    }

    [Authorize]
    [HttpGet("admin/inventory")]
    public async Task<IActionResult> GetInventory()
    {
        if (!User.IsInRole("Admin"))
        {
            if (!User.IsInRole("Confirmatrice") ||
                !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            {
                return Forbid();
            }

            var user = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(item =>
                    item.UserId == userId &&
                    item.RoleId == 3 &&
                    item.IsActive);
            if (user is null)
                return Unauthorized();

            var permissions = ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions);
            if (!permissions.Contains(ConfirmatricePermissionCatalog.Inventory, StringComparer.Ordinal))
                return Forbid();
        }

        var products = await _context.Products
            .AsNoTracking()
            .OrderBy(product => product.Name)
            .Select(product => new
            {
                product.ProductId,
                product.Name,
                product.Sku,
                product.ImageUrl,
                product.IsActive,
                product.IsAvailable,
                product.MinStockThreshold,
                product.SubCategoryId,
                SubCategoryName = product.SubCategory.Name,
                CategoryName = product.SubCategory.Category.Name,
                Quantity = product.Variants.Any()
                    ? product.Variants.Sum(variant => variant.Quantity)
                    : product.Quantity,
                Variants = product.Variants.Select(variant => new
                {
                    variant.ProductVariantId,
                    variant.Size,
                    variant.Color,
                    variant.Quantity
                }).ToList()
            })
            .ToListAsync();

        return Ok(products.Select(product => new
        {
            product.ProductId,
            product.Name,
            product.Sku,
            product.ImageUrl,
            product.IsActive,
            product.IsAvailable,
            product.MinStockThreshold,
            product.SubCategoryId,
            product.SubCategoryName,
            product.CategoryName,
            product.Quantity,
            IsOutOfStock = product.Quantity == 0,
            IsLowStock = product.Quantity > 0 && product.Quantity <= product.MinStockThreshold,
            product.Variants
        }));
    }

    [Authorize(Roles = "Admin")]
    [HttpPatch("{id:int}/inventory")]
    public async Task<IActionResult> UpdateInventory(int id, UpdateInventoryRequest request)
    {
        if (request.MinStockThreshold < 0)
            return BadRequest(new { message = "Stock threshold cannot be negative." });

        var product = await _context.Products
            .Include(item => item.Variants)
            .FirstOrDefaultAsync(item => item.ProductId == id);

        if (product is null)
            return NotFound(new { message = "Product not found." });

        if (product.Variants.Count > 0)
        {
            if (request.Variants is null ||
                request.Variants.Count != product.Variants.Count ||
                ValidateVariants(request.Variants) is not null)
            {
                return BadRequest(new
                {
                    message = "Provide a non-negative stock value for every existing size and color variant."
                });
            }

            foreach (var requestedVariant in request.Variants)
            {
                var existingVariant = product.Variants.FirstOrDefault(variant =>
                    string.Equals(variant.Size, NormalizeVariantValue(requestedVariant.Size), StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(variant.Color, NormalizeVariantValue(requestedVariant.Color), StringComparison.OrdinalIgnoreCase));

                if (existingVariant is null)
                    return BadRequest(new { message = "Stock entries must match the product's existing variants." });

                existingVariant.Quantity = requestedVariant.Quantity;
            }

            product.Quantity = product.Variants.Sum(variant => variant.Quantity);
        }
        else
        {
            if (request.Quantity is null or < 0 || request.Variants is { Count: > 0 })
                return BadRequest(new { message = "Provide a non-negative product stock quantity." });

            product.Quantity = request.Quantity.Value;
        }

        product.MinStockThreshold = request.MinStockThreshold;
        product.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            product.ProductId,
            product.Quantity,
            product.MinStockThreshold,
            Variants = product.Variants.Select(variant => new
            {
                variant.Size,
                variant.Color,
                variant.Quantity
            })
        });
    }

    // POST: api/Products
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> CreateProduct(
        [FromBody] ProductRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { message = "Product name is required." });

        if (string.IsNullOrWhiteSpace(request.Sku))
            return BadRequest(new { message = "SKU is required." });

        if (request.Name.Length > 200)
            return BadRequest(new { message = "Name cannot exceed 200 characters." });

        if (request.Sku.Length > 100)
            return BadRequest(new { message = "SKU cannot exceed 100 characters." });

        var productFieldsError = ValidateProductFields(request);
        if (productFieldsError != null)
            return BadRequest(new { message = productFieldsError });

        if (request.Price <= 0)
            return BadRequest(new { message = "Price must be greater than zero." });

        if (request.OriginalPrice.HasValue && request.OriginalPrice.Value < 0)
            return BadRequest(new { message = "Original price cannot be negative." });

        if (request.Quantity < 0 || request.MinStockThreshold < 0)
            return BadRequest(new { message = "Stock values cannot be negative." });

        var variantError = ValidateVariants(request.Variants);
        if (variantError != null)
            return BadRequest(new { message = variantError });

        var fashionVariantError = ValidateFashionVariants(request);
        if (fashionVariantError != null)
            return BadRequest(new { message = fashionVariantError });

        var subCategory = await _context.SubCategories
            .Include(s => s.Category)
            .FirstOrDefaultAsync(s => s.SubCategoryId == request.SubCategoryId);

        if (subCategory == null)
            return BadRequest(new { message = "Subcategory not found." });

        if (request.IsFashionProduct && !FashionCategoryNames.Contains(subCategory.Category.Name))
            return BadRequest(new { message = "Fashion products must use a fashion category." });

        if (request.SupplierId.HasValue)
        {
            var supplierExists = await _context.Suppliers
                .AnyAsync(s => s.SupplierId == request.SupplierId.Value);

            if (!supplierExists)
                return BadRequest(new { message = "Supplier not found." });
        }

        if (request.DiscountId.HasValue)
        {
            var discountExists = await _context.Discounts
                .AnyAsync(d => d.DiscountId == request.DiscountId.Value);

            if (!discountExists)
                return BadRequest(new { message = "Discount not found." });
        }

        var sku = request.Sku.Trim();

        var skuExists = await _context.Products
            .AnyAsync(p => p.Sku == sku);

        if (skuExists)
            return Conflict(new { message = "This SKU already exists." });

        var product = new Product
        {
            Name = request.Name.Trim(),
            Description = request.Description,
            Brand = request.Brand?.Trim(),
            Sku = sku,
            Price = request.Price,
            OriginalPrice = request.OriginalPrice,
            Quantity = request.Variants?.Sum(v => v.Quantity) ?? request.Quantity,
            MinStockThreshold = request.MinStockThreshold,
            ImageUrl = request.ImageUrl?.Trim(),
            Colors = request.Colors?.Trim(),
            Sizes = request.Sizes?.Trim(),
            Material = request.Material?.Trim(),
            Fit = request.Fit?.Trim(),
            CareInstructions = request.CareInstructions?.Trim(),
            SizeGuide = request.SizeGuide?.Trim(),
            Specifications = request.Specifications?.Trim(),
            IsFashionProduct = request.IsFashionProduct,
            SubCategoryId = request.SubCategoryId,
            SupplierId = request.SupplierId,
            DiscountId = request.DiscountId,
            IsActive = true,
            IsAvailable = request.IsAvailable,
            CreatedAt = DateTime.UtcNow
        };

        if (request.Variants != null)
        {
            foreach (var variant in request.Variants)
            {
                product.Variants.Add(new ProductVariant
                {
                    Size = NormalizeVariantValue(variant.Size),
                    Color = NormalizeVariantValue(variant.Color),
                    Quantity = variant.Quantity
                });
            }
        }

        _context.Products.Add(product);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "Unable to create product. Check SKU and related data." });
        }

        return CreatedAtAction(
            nameof(GetProductById),
            new { id = product.ProductId },
            new
            {
                product.ProductId,
                product.Name,
                product.Sku,
                product.Price,
                product.Quantity
            });
    }

    // PUT: api/Products/5
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateProduct(
        int id,
        [FromBody] ProductRequest request)
    {
        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.ProductId == id);

        if (product == null)
            return NotFound(new { message = "Product not found." });

        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { message = "Product name is required." });

        if (string.IsNullOrWhiteSpace(request.Sku))
            return BadRequest(new { message = "SKU is required." });

        var productFieldsError = ValidateProductFields(request);
        if (productFieldsError != null)
            return BadRequest(new { message = productFieldsError });

        if (request.Price <= 0)
            return BadRequest(new { message = "Price must be greater than zero." });

        if (request.OriginalPrice.HasValue && request.OriginalPrice.Value < 0)
            return BadRequest(new { message = "Original price cannot be negative." });

        if (request.Quantity < 0 || request.MinStockThreshold < 0)
            return BadRequest(new { message = "Stock values cannot be negative." });

        var variantError = ValidateVariants(request.Variants);
        if (variantError != null)
            return BadRequest(new { message = variantError });

        var fashionVariantError = ValidateFashionVariants(request);
        if (fashionVariantError != null)
            return BadRequest(new { message = fashionVariantError });

        var subCategory = await _context.SubCategories
            .Include(s => s.Category)
            .FirstOrDefaultAsync(s => s.SubCategoryId == request.SubCategoryId);

        if (subCategory == null)
            return BadRequest(new { message = "Subcategory not found." });

        if (request.IsFashionProduct && !FashionCategoryNames.Contains(subCategory.Category.Name))
            return BadRequest(new { message = "Fashion products must use a fashion category." });

        if (request.SupplierId.HasValue)
        {
            var supplierExists = await _context.Suppliers
                .AnyAsync(s => s.SupplierId == request.SupplierId.Value);

            if (!supplierExists)
                return BadRequest(new { message = "Supplier not found." });
        }

        if (request.DiscountId.HasValue)
        {
            var discountExists = await _context.Discounts
                .AnyAsync(d => d.DiscountId == request.DiscountId.Value);

            if (!discountExists)
                return BadRequest(new { message = "Discount not found." });
        }

        var sku = request.Sku.Trim();

        var skuExists = await _context.Products
            .AnyAsync(p => p.Sku == sku && p.ProductId != id);

        if (skuExists)
            return Conflict(new { message = "This SKU already exists." });

        product.Name = request.Name.Trim();
        product.Description = request.Description;
        product.Brand = request.Brand?.Trim();
        product.Sku = sku;
        product.Price = request.Price;
        product.OriginalPrice = request.OriginalPrice;
        product.Quantity = request.Variants?.Sum(v => v.Quantity) ?? request.Quantity;
        product.MinStockThreshold = request.MinStockThreshold;
        product.ImageUrl = request.ImageUrl?.Trim();
        product.Colors = request.Colors?.Trim();
        product.Sizes = request.Sizes?.Trim();
        product.Material = request.Material?.Trim();
        product.Fit = request.Fit?.Trim();
        product.CareInstructions = request.CareInstructions?.Trim();
        product.SizeGuide = request.SizeGuide?.Trim();
        product.Specifications = request.Specifications?.Trim();
        product.IsFashionProduct = request.IsFashionProduct;
        product.SubCategoryId = request.SubCategoryId;
        product.SupplierId = request.SupplierId;
        product.DiscountId = request.DiscountId;
        product.IsAvailable = request.IsAvailable;
        product.UpdatedAt = DateTime.UtcNow;

        try
        {
            if (request.Variants != null)
                await SyncVariantsAsync(product.ProductId, request.Variants);

            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "Unable to update product. Check SKU and related data." });
        }

        return Ok(new { message = "Product updated successfully." });
    }

    // Soft delete
    // DELETE: api/Products/5
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.ProductId == id);

        if (product == null)
            return NotFound(new { message = "Product not found." });

        // Vérifier si le produit a déjà été vendu
        var hasSales = await _context.OrderItems
            .AnyAsync(oi => oi.ProductId == id);

        if (hasSales)
        {
            return Conflict(new
            {
                message = "Impossible de supprimer ce produit : il existe déjà dans l'historique des commandes. Vous pouvez le désactiver."
            });
        }

        // Suppression définitive si aucune vente
        _context.Products.Remove(product);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new
            {
                message = "Impossible de supprimer ce produit car il est encore utilisé dans d'autres données (panier, avis, etc.)."
            });
        }

        return Ok(new
        {
            message = "Product deleted successfully."
        });
    }

    private async Task SyncVariantsAsync(int productId, IReadOnlyCollection<ProductVariantRequest> requested)
    {
        var existing = await _context.ProductVariants
            .Where(variant => variant.ProductId == productId)
            .ToListAsync();

        foreach (var variant in requested)
        {
            var size = NormalizeVariantValue(variant.Size);
            var color = NormalizeVariantValue(variant.Color);
            var match = existing.FirstOrDefault(current =>
                string.Equals(current.Size, size, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(current.Color, color, StringComparison.OrdinalIgnoreCase));

            if (match == null)
            {
                _context.ProductVariants.Add(new ProductVariant
                {
                    ProductId = productId,
                    Size = size,
                    Color = color,
                    Quantity = variant.Quantity
                });
            }
            else
            {
                match.Quantity = variant.Quantity;
                existing.Remove(match);
            }
        }

        _context.ProductVariants.RemoveRange(existing);
    }

    private static string? ValidateVariants(IReadOnlyCollection<ProductVariantRequest>? variants)
    {
        if (variants == null)
            return null;

        if (variants.Count > 500)
            return "A product cannot have more than 500 size/color combinations.";

        if (variants.Any(variant =>
                variant.Quantity < 0 ||
                variant.Size?.Length > 50 ||
                variant.Color?.Length > 100))
        {
            return "Variant values exceed their limits or have negative stock.";
        }

        var keys = variants.Select(variant =>
            $"{NormalizeVariantValue(variant.Size)}\u001f{NormalizeVariantValue(variant.Color)}");

        return keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() == variants.Count
            ? null
            : "Duplicate size and color combinations are not allowed.";
    }

    private static string? ValidateFashionVariants(ProductRequest request)
    {
        if (!request.IsFashionProduct)
            return null;

        if (request.Variants is not { Count: > 0 })
            return "Fashion products require at least one size/color stock entry.";

        var sizes = request.Sizes?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        var colors = request.Colors?
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(value => NormalizeVariantValue(value.Split('|', 2)[0]))
            .ToArray() ?? [];

        if (request.Variants.Any(variant =>
                (sizes.Length > 0 && !sizes.Contains(NormalizeVariantValue(variant.Size), StringComparer.OrdinalIgnoreCase)) ||
                (sizes.Length == 0 && !string.IsNullOrWhiteSpace(variant.Size)) ||
                (colors.Length > 0 && !colors.Contains(NormalizeVariantValue(variant.Color), StringComparer.OrdinalIgnoreCase)) ||
                (colors.Length == 0 && !string.IsNullOrWhiteSpace(variant.Color))))
        {
            return "Stock entries must match the product's listed sizes and colors.";
        }

        return null;
    }

    private static string? ValidateProductFields(ProductRequest request)
    {
        return request.Name.Length > 200 ||
               request.Sku.Length > 100 ||
               request.Brand?.Length > 100 ||
               request.ImageUrl?.Length > 500 ||
               request.Colors?.Length > 500 ||
               request.Sizes?.Length > 500 ||
               request.Material?.Length > 200 ||
               request.Fit?.Length > 100 ||
               request.CareInstructions?.Length > 1000 ||
               request.SizeGuide?.Length > 1000 ||
               request.Specifications?.Length > 1000
            ? "One or more product fields exceed their maximum length."
            : null;
    }

    private static string NormalizeVariantValue(string? value) => value?.Trim() ?? string.Empty;
}

public class ProductRequest
{
    public int SubCategoryId { get; set; }
    public int? SupplierId { get; set; }
    public int? DiscountId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Brand { get; set; }
    public string Sku { get; set; } = string.Empty;

    public decimal? OriginalPrice { get; set; }
    public decimal Price { get; set; }

    public string? ImageUrl { get; set; }
    public string? Colors { get; set; }
    public string? Sizes { get; set; }
    public string? Material { get; set; }
    public string? Fit { get; set; }
    public string? CareInstructions { get; set; }
    public string? SizeGuide { get; set; }
    public string? Specifications { get; set; }

    public bool IsFashionProduct { get; set; }
    public List<ProductVariantRequest>? Variants { get; set; }

    public int Quantity { get; set; }
    public int MinStockThreshold { get; set; }

    public bool IsAvailable { get; set; } = true;
}

public record ProductVariantRequest(string? Size, string? Color, int Quantity);

public record UpdateInventoryRequest(
    int? Quantity,
    int MinStockThreshold,
    List<ProductVariantRequest>? Variants
);
