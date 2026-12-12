using System.Security.Cryptography;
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
[Authorize(Roles = "Admin")]
public sealed class WhatsAppAdminController : ControllerBase
{
    private const string GraphApiVersion = "v27.0";
    private readonly ApplicationDbContext _context;
    private readonly WhatsAppCredentialProtector _protector;
    private readonly IHttpClientFactory _httpClientFactory;

    public WhatsAppAdminController(
        ApplicationDbContext context,
        WhatsAppCredentialProtector protector,
        IHttpClientFactory httpClientFactory)
    {
        _context = context;
        _protector = protector;
        _httpClientFactory = httpClientFactory;
    }

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        var settings = await _context.WhatsAppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);

        return Ok(new
        {
            PhoneNumberId = settings?.PhoneNumberId,
            DisplayPhoneNumber = settings?.DisplayPhoneNumber,
            HasAccessToken = !string.IsNullOrWhiteSpace(settings?.AccessTokenProtected),
            HasAppSecret = !string.IsNullOrWhiteSpace(settings?.AppSecretProtected),
            HasVerifyToken = !string.IsNullOrWhiteSpace(settings?.VerifyTokenProtected),
            WebhookUrl = $"{Request.Scheme}://{Request.Host}/api/WhatsAppWebhook"
        });
    }

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings(UpdateWhatsAppSettingsRequest request)
    {
        var phoneNumberId = request.PhoneNumberId?.Trim();
        if (string.IsNullOrWhiteSpace(phoneNumberId) ||
            phoneNumberId.Length > 100 ||
            phoneNumberId.Any(character => character is < '0' or > '9'))
        {
            return BadRequest(new { message = "Enter the numeric Meta Phone Number ID." });
        }

        if (request.DisplayPhoneNumber?.Length > 30 ||
            request.AccessToken?.Length > 5000 ||
            request.AppSecret?.Length > 500 ||
            request.VerifyToken?.Length > 500)
        {
            return BadRequest(new { message = "One or more WhatsApp settings exceed the allowed length." });
        }

        var settings = await _context.WhatsAppSettings
            .FirstOrDefaultAsync(item => item.Id == 1);
        if (settings is null)
        {
            settings = new WhatsAppSettings { Id = 1 };
            _context.WhatsAppSettings.Add(settings);
        }

        settings.PhoneNumberId = phoneNumberId;
        settings.DisplayPhoneNumber = string.IsNullOrWhiteSpace(request.DisplayPhoneNumber)
            ? null
            : request.DisplayPhoneNumber.Trim();
        settings.AccessTokenProtected = ProtectIfProvided(request.AccessToken, settings.AccessTokenProtected);
        settings.AppSecretProtected = ProtectIfProvided(request.AppSecret, settings.AppSecretProtected);
        settings.VerifyTokenProtected = ProtectIfProvided(request.VerifyToken, settings.VerifyTokenProtected);
        settings.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return Ok(new { message = "WhatsApp settings saved." });
    }

    [HttpPost("test")]
    public async Task<IActionResult> TestConnection()
    {
        var settings = await _context.WhatsAppSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == 1);

        if (settings is null ||
            string.IsNullOrWhiteSpace(settings.PhoneNumberId) ||
            string.IsNullOrWhiteSpace(settings.AccessTokenProtected))
        {
            return Conflict(new { message = "Save a Phone Number ID and access token before testing." });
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
                message = "The stored WhatsApp credential cannot be decrypted. Re-enter it in settings."
            });
        }

        var client = _httpClientFactory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://graph.facebook.com/{GraphApiVersion}/{Uri.EscapeDataString(settings.PhoneNumberId)}?fields=display_phone_number,verified_name");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    message = $"Meta rejected the connection test (HTTP {(int)response.StatusCode}). Check the token and Phone Number ID."
                });
            }

            var payload = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(payload);
            var displayPhoneNumber = document.RootElement.TryGetProperty("display_phone_number", out var phone)
                ? phone.GetString()
                : settings.DisplayPhoneNumber;

            return Ok(new { displayPhoneNumber });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Meta could not be reached. Try again later." });
        }
        catch (JsonException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { message = "Meta returned an invalid connection response." });
        }
    }

    private string? ProtectIfProvided(string? value, string? currentValue) =>
        string.IsNullOrWhiteSpace(value) ? currentValue : _protector.Protect(value.Trim());
}

public sealed record UpdateWhatsAppSettingsRequest(
    string? PhoneNumberId,
    string? DisplayPhoneNumber,
    string? AccessToken,
    string? AppSecret,
    string? VerifyToken);
