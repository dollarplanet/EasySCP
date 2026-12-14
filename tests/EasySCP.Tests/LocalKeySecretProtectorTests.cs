using EasySCP.Services;

namespace EasySCP.Tests;

public sealed class LocalKeySecretProtectorTests
{
    [Fact]
    public void ProtectAndUnprotect_RoundTrips()
    {
        using var directory = new TempDirectory();
        var protector = new LocalKeySecretProtector(directory.Path);

        var ciphertext = protector.Protect("p@ssw0rd-üñîçødé");

        Assert.NotEqual("p@ssw0rd-üñîçødé", ciphertext);
        Assert.StartsWith("v1:", ciphertext);
        Assert.Equal("p@ssw0rd-üñîçødé", protector.Unprotect(ciphertext));
    }

    [Fact]
    public void Protect_UsesFreshNonceForEveryValue()
    {
        using var directory = new TempDirectory();
        var protector = new LocalKeySecretProtector(directory.Path);

        Assert.NotEqual(protector.Protect("same"), protector.Protect("same"));
    }

    [Fact]
    public void Unprotect_RejectsTamperedPayload()
    {
        using var directory = new TempDirectory();
        var protector = new LocalKeySecretProtector(directory.Path);
        var ciphertext = protector.Protect("secret");
        var tampered = ciphertext[..^4] + (ciphertext[^4] == 'A' ? "BBBB" : "AAAA");

        Assert.ThrowsAny<Exception>(() => protector.Unprotect(tampered));
    }

    [Fact]
    public void KeyFile_IsCreatedWithOwnerOnlyPermissionsOnUnix()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TempDirectory();
        var protector = new LocalKeySecretProtector(directory.Path);
        protector.Protect("value");

        var mode = File.GetUnixFileMode(Path.Combine(directory.Path, "secret.key"));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
    }

    [Fact]
    public void Protector_LoadsPersistedKeyAcrossInstances()
    {
        using var directory = new TempDirectory();
        var first = new LocalKeySecretProtector(directory.Path);
        var ciphertext = first.Protect("persisted");

        var second = new LocalKeySecretProtector(directory.Path);

        Assert.Equal("persisted", second.Unprotect(ciphertext));
    }
}
