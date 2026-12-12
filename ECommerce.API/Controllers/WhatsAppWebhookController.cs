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
[AllowAnonymous]
public sealed class WhatsAppWebhookController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly WhatsAppCredentialProtector _protector;

    public WhatsAppWebhookController(
        ApplicationDbContext context,
        WhatsAppCredentialProtector protector)
    {
        _context = context;
        _protector = protector;
    }

    [HttpGet]
    public async Task<IActionResult> Verify(
        [FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? verifyToken,
        [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        var settings = await _context.WhatsAppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);
        if (settings is null || string.IsNullOrWhiteSpace(settings.VerifyTokenProtected))
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        string expectedToken;
        try
        {
            expectedToken = _protector.Unprotect(settings.VerifyTokenProtected);
        }
        catch (CryptographicException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        if (mode != "subscribe" || string.IsNullOrWhiteSpace(verifyToken) ||
            string.IsNullOrWhiteSpace(challenge) || !FixedTimeEquals(verifyToken, expectedToken))
        {
            return Forbid();
        }

        return Content(challenge, "text/plain");
    }

    [HttpPost]
    [RequestSizeLimit(1_048_576)]
    public async Task<IActionResult> Receive()
    {
        var settings = await _context.WhatsAppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);
        if (settings is null || string.IsNullOrWhiteSpace(settings.AppSecretProtected))
            return StatusCode(StatusCodes.Status503ServiceUnavailable);

        string appSecret;
        try
        {
            appSecret = _protector.Unprotect(settings.AppSecretProtected);
        }
        catch (CryptographicException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, HttpContext.RequestAborted);
        var body = buffer.ToArray();
        var signature = Request.Headers["X-Hub-Signature-256"].ToString();
        if (!IsValidSignature(body, appSecret, signature))
            return Unauthorized();

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return BadRequest(new { message = "Webhook body is not valid JSON." });
        }

        using (document)
        {
            var conversationsByPhone = new Dictionary<string, WhatsAppConversation>(StringComparer.Ordinal);
            var receivedMessageIds = new HashSet<string>(StringComparer.Ordinal);
            if (TryGetArray(document.RootElement, "entry", out var entries))
            {
                foreach (var entry in entries.EnumerateArray())
                {
                    if (!TryGetArray(entry, "changes", out var changes))
                        continue;

                    foreach (var change in changes.EnumerateArray())
                    {
                        if (!TryGetProperty(change, "value", out var value))
                            continue;

                        var phoneNumberId = GetString(GetProperty(value, "metadata"), "phone_number_id");
                        if (!string.IsNullOrWhiteSpace(settings.PhoneNumberId) &&
                            !string.IsNullOrWhiteSpace(phoneNumberId) &&
                            !string.Equals(settings.PhoneNumberId, phoneNumberId, StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (TryGetArray(value, "statuses", out var statuses))
                        {
                            foreach (var status in statuses.EnumerateArray())
                            {
                                var messageId = GetString(status, "id");
                                var messageStatus = GetString(status, "status");
                                if (string.IsNullOrWhiteSpace(messageId) || string.IsNullOrWhiteSpace(messageStatus))
                                    continue;

                                var storedMessage = await _context.WhatsAppMessages
                                    .FirstOrDefaultAsync(message =>
                                        message.WhatsAppMessageIdFromProvider == messageId);
                                if (storedMessage is not null)
                                    storedMessage.Status = messageStatus.ToUpperInvariant();
                            }
                        }

                        if (!TryGetArray(value, "messages", out var messages))
                            continue;

                        foreach (var message in messages.EnumerateArray())
                        {
                            var providerMessageId = GetString(message, "id");
                            var from = GetString(message, "from");
                            if (string.IsNullOrWhiteSpace(providerMessageId) ||
                                string.IsNullOrWhiteSpace(from) ||
                                !receivedMessageIds.Add(providerMessageId) ||
                                await _context.WhatsAppMessages.AnyAsync(stored =>
                                    stored.WhatsAppMessageIdFromProvider == providerMessageId))
                            {
                                continue;
                            }

                            var normalizedPhone = PhoneNumberNormalizer.NormalizeOrNull(from);
                            if (normalizedPhone is null)
                                continue;

                            var phoneNumber = PhoneNumberNormalizer.ToE164(normalizedPhone);
                            if (!conversationsByPhone.TryGetValue(phoneNumber, out var conversation))
                            {
                                conversation = await _context.WhatsAppConversations
                                    .FirstOrDefaultAsync(item => item.PhoneNumber == phoneNumber)
                                    ?? new WhatsAppConversation
                                    {
                                        PhoneNumber = phoneNumber,
                                        LastMessageAt = DateTime.UtcNow
                                    };
                                if (_context.Entry(conversation).State == EntityState.Detached)
                                    _context.WhatsAppConversations.Add(conversation);
                                conversationsByPhone[phoneNumber] = conversation;
                            }

                            var customerName = GetContactName(value, normalizedPhone);
                            if (!string.IsNullOrWhiteSpace(customerName))
                                conversation.CustomerName = customerName[..Math.Min(customerName.Length, 150)];

                            var createdAt = ParseTimestamp(GetString(message, "timestamp"));
                            var messageType = GetString(message, "type") ?? "unknown";
                            var messageBody = GetMessageBody(message, messageType);
                            conversation.LastMessageAt = createdAt;
                            conversation.LastInboundAt = createdAt;
                            conversation.LastMessagePreview = messageBody[..Math.Min(messageBody.Length, 1000)];
                            conversation.UnreadCount++;

                            _context.WhatsAppMessages.Add(new WhatsAppMessage
                            {
                                Conversation = conversation,
                                WhatsAppMessageIdFromProvider = providerMessageId,
                                Direction = "INBOUND",
                                MessageType = messageType[..Math.Min(messageType.Length, 30)],
                                Body = messageBody[..Math.Min(messageBody.Length, 4000)],
                                Status = "RECEIVED",
                                CreatedAt = createdAt
                            });
                        }
                    }
                }
            }

            await _context.SaveChangesAsync();
        }

        return Ok();
    }

    private static bool IsValidSignature(byte[] body, string secret, string signature)
    {
        if (!signature.StartsWith("sha256=", StringComparison.Ordinal))
            return false;

        try
        {
            var supplied = Convert.FromHexString(signature[7..]);
            var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
            return supplied.Length == expected.Length &&
                CryptographicOperations.FixedTimeEquals(supplied, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool FixedTimeEquals(string first, string second)
    {
        var firstBytes = Encoding.UTF8.GetBytes(first);
        var secondBytes = Encoding.UTF8.GetBytes(second);
        return firstBytes.Length == secondBytes.Length &&
            CryptographicOperations.FixedTimeEquals(firstBytes, secondBytes);
    }

    private static DateTime ParseTimestamp(string? value)
    {
        if (long.TryParse(value, out var unixTime) &&
            unixTime >= DateTimeOffset.MinValue.ToUnixTimeSeconds() &&
            unixTime <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return DateTimeOffset.FromUnixTimeSeconds(unixTime).UtcDateTime;
        }

        return DateTime.UtcNow;
    }

    private static string GetMessageBody(JsonElement message, string messageType)
    {
        if (messageType == "text")
            return GetString(GetProperty(message, "text"), "body") ?? string.Empty;

        if (messageType == "interactive")
        {
            var interactive = GetProperty(message, "interactive");
            return GetString(GetProperty(interactive, "button_reply"), "title") ??
                GetString(GetProperty(interactive, "list_reply"), "title") ??
                "[Interactive response]";
        }

        var media = GetProperty(message, messageType);
        return GetString(media, "caption") ??
            GetString(media, "filename") ??
            $"[{messageType} message]";
    }

    private static string? GetContactName(JsonElement value, string normalizedPhone)
    {
        if (!TryGetArray(value, "contacts", out var contacts))
            return null;

        foreach (var contact in contacts.EnumerateArray())
        {
            var contactPhone = PhoneNumberNormalizer.NormalizeOrNull(GetString(contact, "wa_id"));
            if (contactPhone == normalizedPhone)
                return GetString(GetProperty(contact, "profile"), "name");
        }

        return null;
    }

    private static JsonElement GetProperty(JsonElement element, string propertyName) =>
        TryGetProperty(element, propertyName, out var value) ? value : default;

    private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
            return element.TryGetProperty(propertyName, out value);

        value = default;
        return false;
    }

    private static bool TryGetArray(JsonElement element, string propertyName, out JsonElement value)
    {
        if (TryGetProperty(element, propertyName, out value) && value.ValueKind == JsonValueKind.Array)
            return true;

        value = default;
        return false;
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        TryGetProperty(element, propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
