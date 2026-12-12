using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Models;

public sealed class WhatsAppSettings
{
    [Key]
    public int Id { get; set; } = 1;

    [StringLength(100)]
    public string? PhoneNumberId { get; set; }

    [StringLength(30)]
    public string? DisplayPhoneNumber { get; set; }

    public string? AccessTokenProtected { get; set; }

    public string? AppSecretProtected { get; set; }

    public string? VerifyTokenProtected { get; set; }

    [Precision(0)]
    public DateTime? UpdatedAt { get; set; }
}
