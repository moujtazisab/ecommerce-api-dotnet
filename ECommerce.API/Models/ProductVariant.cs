using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Models;

[Index(nameof(ProductId), nameof(Size), nameof(Color), Name = "UQ_ProductVariants_Product_Size_Color", IsUnique = true)]
public class ProductVariant
{
    [Key]
    public int ProductVariantId { get; set; }

    public int ProductId { get; set; }

    [StringLength(50)]
    public string Size { get; set; } = string.Empty;

    [StringLength(100)]
    public string Color { get; set; } = string.Empty;

    public int Quantity { get; set; }

    [ForeignKey(nameof(ProductId))]
    [InverseProperty(nameof(Product.Variants))]
    public virtual Product Product { get; set; } = null!;
}
