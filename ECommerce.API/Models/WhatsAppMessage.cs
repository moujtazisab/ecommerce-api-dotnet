using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Models;

[Index(nameof(WhatsAppMessageIdFromProvider), IsUnique = true)]
[Index(nameof(WhatsAppConversationId), nameof(CreatedAt))]
public sealed class WhatsAppMessage
{
    [Key]
    public int Id { get; set; }

    public int WhatsAppConversationId { get; set; }

    [StringLength(255)]
    public string? WhatsAppMessageIdFromProvider { get; set; }

    [StringLength(20)]
    public string Direction { get; set; } = null!;

    [StringLength(30)]
    public string MessageType { get; set; } = "text";

    [StringLength(4000)]
    public string Body { get; set; } = null!;

    [StringLength(30)]
    public string Status { get; set; } = null!;

    public int? SentByUserId { get; set; }

    [Precision(0)]
    public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(WhatsAppConversationId))]
    public WhatsAppConversation Conversation { get; set; } = null!;
}
