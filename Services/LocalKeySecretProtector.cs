using System.Security.Cryptography;
using System.Text;
using EasySCP.Localization;

namespace EasySCP.Services;

/// <summary>
/// Encrypts secrets with AES-GCM using a random 256-bit master key stored next to
/// the configuration file. On Unix-like systems the key file is restricted to the
/// current user (mode 600).
/// </summary>
public sealed class LocalKeySecretProtector : ISecretProtector
{
    private const string Prefix = "v1:";
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private static readonly byte[] AssociatedData = Encoding.UTF8.GetBytes("EasySCP.secret.v1");

    private readonly object _sync = new();
    private readonly string _keyPath;
    private byte[]? _key;

    public LocalKeySecretProtector(string? dataDirectory = null)
    {
        var directory = dataDirectory ?? DefaultDataDirectory;
        Directory.CreateDirectory(directory);
        TryRestrictDirectory(directory);
        _keyPath = Path.Combine(directory, "secret.key");
    }

    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasySCP");

    public string Protect(string plaintext)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        var key = GetOrCreateKey();
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using (var aes = new AesGcm(key, TagSize))
        {
            aes.Encrypt(nonce, plainBytes, cipher, tag, AssociatedData);
        }

        var payload = new byte[NonceSize + TagSize + cipher.Length];
        Buffer.BlockCopy(nonce, 0, payload, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, payload, NonceSize, TagSize);
        Buffer.BlockCopy(cipher, 0, payload, NonceSize + TagSize, cipher.Length);

        return Prefix + Convert.ToBase64String(payload);
    }

    public string Unprotect(string protectedText)
    {
        ArgumentNullException.ThrowIfNull(protectedText);
        if (!protectedText.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new FormatException(LocalizationService.Instance["Secret_UnknownFormat"]);
        }

        var payload = Convert.FromBase64String(protectedText[Prefix.Length..]);
        if (payload.Length < NonceSize + TagSize)
        {
            throw new FormatException(LocalizationService.Instance["Secret_InvalidData"]);
        }

        var nonce = payload.AsSpan(0, NonceSize);
        var tag = payload.AsSpan(NonceSize, TagSize);
        var cipher = payload.AsSpan(NonceSize + TagSize);
        var plainBytes = new byte[cipher.Length];

        using (var aes = new AesGcm(GetOrCreateKey(), TagSize))
        {
            aes.Decrypt(nonce, cipher, tag, plainBytes, AssociatedData);
        }

        return Encoding.UTF8.GetString(plainBytes);
    }

    private byte[] GetOrCreateKey()
    {
        lock (_sync)
        {
            if (_key is not null)
            {
                return _key;
            }

            if (File.Exists(_keyPath))
            {
                var existing = File.ReadAllBytes(_keyPath);
                if (existing.Length != KeySize)
                {
                    throw new CryptographicException(LocalizationService.Instance["Secret_InvalidKeySize"]);
                }

                _key = existing;
                return _key;
            }

            var created = RandomNumberGenerator.GetBytes(KeySize);
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(_keyPath, options))
            {
                stream.Write(created, 0, created.Length);
                stream.Flush(true);
            }

            TryRestrictFile(_keyPath);
            _key = created;
            return _key;
        }
    }

    private static void TryRestrictFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception)
        {
            // Permission hardening is best effort; the app still works without it.
        }
    }

    private static void TryRestrictDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch (Exception)
        {
            // Best effort only.
        }
    }
}
