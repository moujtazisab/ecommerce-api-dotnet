using Microsoft.AspNetCore.DataProtection;

namespace ECommerce.API.Services;

public sealed class WhatsAppCredentialProtector
{
    private readonly IDataProtector _protector;

    public WhatsAppCredentialProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("ECommerce.WhatsApp.CloudApi.v1");
    }

    public string Protect(string value) => _protector.Protect(value);

    public string Unprotect(string value) => _protector.Unprotect(value);
}
