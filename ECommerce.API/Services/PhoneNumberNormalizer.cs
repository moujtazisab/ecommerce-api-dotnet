namespace ECommerce.API.Services;

public static class PhoneNumberNormalizer
{
    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var digits = new System.Text.StringBuilder(value.Length);
        foreach (var character in value.Trim())
        {
            if (character is >= '0' and <= '9')
            {
                digits.Append(character);
                continue;
            }

            if (character is '+' or '(' or ')' or '-' or '.' or ' ' or '\t')
                continue;

            return false;
        }

        if (digits.Length is < 8 or > 15)
            return false;

        normalized = digits.ToString();
        return true;
    }

    public static string? NormalizeOrNull(string? value) =>
        TryNormalize(value, out var normalized) ? normalized : null;

    public static string ToE164(string normalized) => $"+{normalized}";
}
