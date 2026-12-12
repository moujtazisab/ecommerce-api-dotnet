using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Models;

[Index(nameof(PhoneNumber), IsUnique = true)]
[Index(nameof(LastMessageAt))]
public sealed class WhatsAppConversation
{
    [Key]
    public int WhatsAppConversationId { get; set; }

    [StringLength(30)]
    public string PhoneNumber { get; set; } = null!;

    [StringLength(150)]
    public string? CustomerName { get; set; }

    public int UnreadCount { get; set; }

    [StringLength(1000)]
    public string? LastMessagePreview { get; set; }

    [Precision(0)]
    public DateTime LastMessageAt { get; set; }

    [Precision(0)]
    public DateTime? LastInboundAt { get; set; }

    public ICollection<WhatsAppMessage> Messages { get; set; } = new List<WhatsAppMessage>();
}
