using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Models;

[Index("ProductId", Name = "IX_CartItems_ProductId")]
[Index("CartId", "ProductId", "Size", "Color", Name = "UQ_CartItems_Cart_Product_Variant", IsUnique = true)]
public partial class CartItem
{
    [Key]
    public long CartItemId { get; set; }

    public int CartId { get; set; }

    public int ProductId { get; set; }

    [StringLength(50)]
    public string? Size { get; set; }

    [StringLength(100)]
    public string? Color { get; set; }

    public int Quantity { get; set; }

    [Precision(0)]
    public DateTime AddedAt { get; set; }

    [ForeignKey("CartId")]
    [InverseProperty("CartItems")]
    public virtual Cart Cart { get; set; } = null!;

    [ForeignKey("ProductId")]
    [InverseProperty("CartItems")]
    public virtual Product Product { get; set; } = null!;
}
