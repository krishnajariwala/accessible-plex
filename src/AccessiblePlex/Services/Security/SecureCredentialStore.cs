using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Security;

public sealed partial class SecureCredentialStore
{
    private static readonly byte[] AppEntropy = Encoding.UTF8.GetBytes("AccessiblePlex::DPAPI::v1::Credentials");
    private readonly string _credentialsPath;

    public SecureCredentialStore(string? customDirectory = null)
    {
        var dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AccessiblePlex");
        _credentialsPath = Path.Combine(dir, "credentials.dat");
    }

    public string CredentialsPath => _credentialsPath;

    public void Save(StoredCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        var dir = Path.GetDirectoryName(_credentialsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(credentials);
        var encrypted = ProtectedData.Protect(json, AppEntropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_credentialsPath, encrypted);
    }

    public StoredCredentials? Load()
    {
        if (!File.Exists(_credentialsPath))
        {
            return null;
        }

        try
        {
            var encrypted = File.ReadAllBytes(_credentialsPath);
            var decrypted = ProtectedData.Unprotect(encrypted, AppEntropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<StoredCredentials>(decrypted);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException)
        {
            return null;
        }
    }

    public void Clear()
    {
        if (File.Exists(_credentialsPath))
        {
            try
            {
                // Best-effort overwrite before deletion.
                var len = new FileInfo(_credentialsPath).Length;
                if (len > 0 && len <= 1024 * 1024)
                {
                    File.WriteAllBytes(_credentialsPath, new byte[len]);
                }
            }
            catch (IOException)
            {
                // Ignore overwrite failures and proceed to delete.
            }
            File.Delete(_credentialsPath);
        }
    }

    public static byte[] ProtectBytes(byte[] plainBytes)
        => ProtectedData.Protect(plainBytes, AppEntropy, DataProtectionScope.CurrentUser);

    public static byte[] UnprotectBytes(byte[] encryptedBytes)
        => ProtectedData.Unprotect(encryptedBytes, AppEntropy, DataProtectionScope.CurrentUser);

    public static string RedactSensitiveText(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var redacted = TokenQueryRegex().Replace(input, "$1[REDACTED]");
        redacted = TokenHeaderRegex().Replace(redacted, "$1[REDACTED]");
        redacted = ApiKeyHeaderRegex().Replace(redacted, "$1[REDACTED]");
        redacted = BearerHeaderRegex().Replace(redacted, "$1[REDACTED]");
        redacted = QueryKeyRegex().Replace(redacted, "$1[REDACTED]");
        redacted = AuthTokenJsonRegex().Replace(redacted, "$1[REDACTED]$2");
        return redacted;
    }

    [GeneratedRegex(@"(X-Plex-Token=)[^&\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex TokenQueryRegex();

    [GeneratedRegex(@"(X-Plex-Token\s*:\s*)[^\r\n""']+", RegexOptions.IgnoreCase)]
    private static partial Regex TokenHeaderRegex();

    [GeneratedRegex(@"((?:x-api-key|x-goog-api-key)\s*:\s*)[^\r\n""']+", RegexOptions.IgnoreCase)]
    private static partial Regex ApiKeyHeaderRegex();

    [GeneratedRegex(@"(Authorization\s*:\s*Bearer\s+)[^\r\n""'\s]+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerHeaderRegex();

    [GeneratedRegex(@"([?&]key=)[^&\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex QueryKeyRegex();

    [GeneratedRegex(@"(""(?:authToken|accessToken|token|geminiApiKey|claudeApiKey|openAiApiKey)""\s*:\s*"")[^""]+("")", RegexOptions.IgnoreCase)]
    private static partial Regex AuthTokenJsonRegex();
}
