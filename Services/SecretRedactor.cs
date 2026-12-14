namespace EasySCP.Services;

public static class SecretRedactor
{
    public static string Redact(string? message, params string?[] secrets)
    {
        var result = string.IsNullOrWhiteSpace(message) ? "Terjadi kesalahan tanpa detail." : message;
        foreach (var secret in secrets)
        {
            if (!string.IsNullOrEmpty(secret))
            {
                result = result.Replace(secret, "***", StringComparison.Ordinal);
            }
        }

        return result;
    }
}
