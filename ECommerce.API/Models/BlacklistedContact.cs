using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Models;

[Index(nameof(NormalizedPhone), IsUnique = true)]
public sealed class BlacklistedContact
{
    [Key]
    public int BlacklistedContactId { get; set; }

    [StringLength(30)]
    public string PhoneNumber { get; set; } = null!;

    [StringLength(15)]
    public string NormalizedPhone { get; set; } = null!;

    [StringLength(150)]
    public string? CustomerName { get; set; }

    [StringLength(500)]
    public string Reason { get; set; } = null!;

    public bool IsActive { get; set; } = true;

    public int CreatedByUserId { get; set; }

    [Precision(0)]
    public DateTime CreatedAt { get; set; }

    [Precision(0)]
    public DateTime? UpdatedAt { get; set; }

    [ForeignKey(nameof(CreatedByUserId))]
    public User CreatedByUser { get; set; } = null!;
}
