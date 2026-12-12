using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ECommerce.API.Data;
using ECommerce.API.Models;
using ECommerce.API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin,Confirmatrice")]
public sealed class WhatsAppInboxController : ControllerBase
{
    private const string GraphApiVersion = "v27.0";
    private readonly ApplicationDbContext _context;
    private readonly WhatsAppCredentialProtector _protector;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<WhatsAppInboxController> _logger;

    public WhatsAppInboxController(
        ApplicationDbContext context,
        WhatsAppCredentialProtector protector,
        IHttpClientFactory httpClientFactory,
        ILogger<WhatsAppInboxController> logger)
    {
        _context = context;
        _protector = protector;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    [HttpGet("conversations")]
    public async Task<IActionResult> GetConversations([FromQuery] string? search)
    {
        if (!await CanAccessInboxAsync())
            return Forbid();

        var query = _context.WhatsAppConversations.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var value = search.Trim();
            query = query.Where(conversation =>
                conversation.PhoneNumber.Contains(value) ||
                (conversation.CustomerName != null && conversation.CustomerName.Contains(value)));
        }

        var conversations = await query
            .OrderByDescending(conversation => conversation.LastMessageAt)
            .Take(200)
            .Select(conversation => new
            {
                conversation.WhatsAppConversationId,
                conversation.PhoneNumber,
                conversation.CustomerName,
                conversation.UnreadCount,
                conversation.LastMessagePreview,
                conversation.LastMessageAt,
                conversation.LastInboundAt
            })
            .ToListAsync();

        return Ok(conversations);
    }

    [HttpGet("conversations/{id:int}/messages")]
    public async Task<IActionResult> GetMessages(int id)
    {
        if (!await CanAccessInboxAsync())
            return Forbid();

        if (!await _context.WhatsAppConversations.AnyAsync(conversation =>
                conversation.WhatsAppConversationId == id))
        {
            return NotFound(new { message = "WhatsApp conversation not found." });
        }

        var messages = await _context.WhatsAppMessages
            .AsNoTracking()
            .Where(message => message.WhatsAppConversationId == id)
            .OrderByDescending(message => message.CreatedAt)
            .Take(200)
            .OrderBy(message => message.CreatedAt)
            .Select(message => new
            {
                message.Id,
                message.WhatsAppConversationId,
                message.WhatsAppMessageIdFromProvider,
                message.Direction,
                message.MessageType,
                message.Body,
                message.Status,
                message.SentByUserId,
                message.CreatedAt
            })
            .ToListAsync();

        return Ok(messages);
    }

    [HttpPatch("conversations/{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id)
    {
        if (!await CanAccessInboxAsync())
            return Forbid();

        var conversation = await _context.WhatsAppConversations
            .FirstOrDefaultAsync(item => item.WhatsAppConversationId == id);
        if (conversation is null)
            return NotFound(new { message = "WhatsApp conversation not found." });

        conversation.UnreadCount = 0;
        await _context.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("conversations/{id:int}/messages")]
    public async Task<IActionResult> SendMessage(int id, SendWhatsAppMessageRequest request)
    {
        if (!await CanAccessInboxAsync())
            return Forbid();

        var body = request.Body?.Trim();
        if (string.IsNullOrWhiteSpace(body) || body.Length > 4000)
            return BadRequest(new { message = "Message text is required and must be 4000 characters or fewer." });

        var conversation = await _context.WhatsAppConversations
            .FirstOrDefaultAsync(item => item.WhatsAppConversationId == id);
        if (conversation is null)
            return NotFound(new { message = "WhatsApp conversation not found." });

        if (conversation.LastInboundAt is null ||
            DateTime.UtcNow - conversation.LastInboundAt.Value > TimeSpan.FromHours(24))
        {
            return Conflict(new { message = "The 24-hour service window has expired. Use an approved WhatsApp template." });
        }

        var settings = await _context.WhatsAppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);
        if (settings is null ||
            string.IsNullOrWhiteSpace(settings.PhoneNumberId) ||
            string.IsNullOrWhiteSpace(settings.AccessTokenProtected))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "WhatsApp Business is not configured by an administrator."
            });
        }

        string accessToken;
        try
        {
            accessToken = _protector.Unprotect(settings.AccessTokenProtected);
        }
        catch (CryptographicException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "The WhatsApp credential cannot be decrypted. Ask an administrator to re-enter it."
            });
        }

        if (!PhoneNumberNormalizer.TryNormalize(conversation.PhoneNumber, out var recipient))
            return Conflict(new { message = "This conversation does not contain a valid international phone number." });

        var currentUserId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedUserId)
            ? parsedUserId
            : (int?)null;
        var outgoingMessage = new WhatsAppMessage
        {
            Conversation = conversation,
            Direction = "OUTBOUND",
            MessageType = "text",
            Body = body,
            Status = "SENDING",
            SentByUserId = currentUserId,
            CreatedAt = DateTime.UtcNow
        };
        _context.WhatsAppMessages.Add(outgoingMessage);
        await _context.SaveChangesAsync();

        var client = _httpClientFactory.CreateClient();
        using var requestMessage = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://graph.facebook.com/{GraphApiVersion}/{Uri.EscapeDataString(settings.PhoneNumberId)}/messages");
        requestMessage.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        requestMessage.Content = new StringContent(
            JsonSerializer.Serialize(new
            {
                messaging_product = "whatsapp",
                to = recipient,
                type = "text",
                text = new { body, preview_url = false }
            }),
            Encoding.UTF8,
            "application/json");

        try
        {
            using var response = await client.SendAsync(requestMessage, HttpContext.RequestAborted);
            if (!response.IsSuccessStatusCode)
            {
                outgoingMessage.Status = "FAILED";
                await _context.SaveChangesAsync();
                _logger.LogWarning("Meta rejected an outgoing WhatsApp message with status {StatusCode}.", (int)response.StatusCode);
                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    message = $"Meta could not send the message (HTTP {(int)response.StatusCode}). Check the WhatsApp configuration."
                });
            }

            var responseBody = await response.Content.ReadAsStringAsync(HttpContext.RequestAborted);
            outgoingMessage.Status = "SENT";
            try
            {
                using var document = JsonDocument.Parse(responseBody);
                if (document.RootElement.TryGetProperty("messages", out var messages) &&
                    messages.ValueKind == JsonValueKind.Array &&
                    messages.GetArrayLength() > 0 &&
                    messages[0].TryGetProperty("id", out var messageId))
                {
                    outgoingMessage.WhatsAppMessageIdFromProvider = messageId.GetString();
                }
            }
            catch (JsonException)
            {
                _logger.LogWarning("Meta accepted a WhatsApp message but returned an unreadable message identifier.");
            }

            conversation.LastMessageAt = DateTime.UtcNow;
            conversation.LastMessagePreview = body[..Math.Min(body.Length, 1000)];
            await _context.SaveChangesAsync();

            return Ok(new { outgoingMessage.Id, outgoingMessage.Status, outgoingMessage.CreatedAt });
        }
        catch (HttpRequestException)
        {
            outgoingMessage.Status = "FAILED";
            await _context.SaveChangesAsync();
            _logger.LogWarning("Meta could not be reached while sending a WhatsApp message.");
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Meta could not be reached. The message was not sent." });
        }
        catch (TaskCanceledException) when (!HttpContext.RequestAborted.IsCancellationRequested)
        {
            outgoingMessage.Status = "FAILED";
            await _context.SaveChangesAsync();
            _logger.LogWarning("The Meta WhatsApp message request timed out.");
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Meta timed out. The message was not confirmed as sent." });
        }
    }

    private async Task<bool> CanAccessInboxAsync()
    {
        if (User.IsInRole("Admin"))
            return true;

        if (!User.IsInRole("Confirmatrice") ||
            !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return false;
        }

        var user = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(item =>
                item.UserId == userId &&
                item.RoleId == 3 &&
                item.IsActive);
        return user is not null &&
            ConfirmatricePermissionCatalog.Read(user.ConfirmatricePermissions)
                .Contains(ConfirmatricePermissionCatalog.WhatsApp, StringComparer.Ordinal);
    }
}

public sealed record SendWhatsAppMessageRequest(string? Body);
