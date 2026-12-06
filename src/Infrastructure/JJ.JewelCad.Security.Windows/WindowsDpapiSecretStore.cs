using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Security.Windows;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class WindowsDpapiSecretStore : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("JJ-JEWEL-CAD|user-secrets|v1");
    private readonly string _directory;

    public WindowsDpapiSecretStore(string? directory = null)
    {
        _directory = string.IsNullOrWhiteSpace(directory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JJ-JEWEL-CAD", "Secrets")
            : Path.GetFullPath(directory);
    }

    public async Task SaveAsync(string key, ReadOnlyMemory<byte> secret, CancellationToken cancellationToken)
    {
        if (secret.IsEmpty) throw new ArgumentException("Secret cannot be empty.", nameof(secret));
        var plaintext = secret.ToArray();
        byte[]? encrypted = null;
        try
        {
            encrypted = ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(_directory);
            var path = GetPath(key);
            var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await stream.WriteAsync(encrypted, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
        }
    }

    public async Task<byte[]?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var path = GetPath(key);
        if (!File.Exists(path)) return null;
        var protectedBytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        try
        {
            return ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException("The stored secret cannot be decrypted for the current Windows user.", exception);
        }
        finally { CryptographicOperations.ZeroMemory(protectedBytes); }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetPath(key);
        if (File.Exists(path))
        {
            try
            {
                var length = new FileInfo(path).Length;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    var zeros = new byte[Math.Min((int)Math.Max(length, 1), 64 * 1024)];
                    long remaining = length;
                    while (remaining > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var count = (int)Math.Min(remaining, zeros.Length);
                        stream.Write(zeros, 0, count);
                        remaining -= count;
                    }
                    stream.Flush(flushToDisk: true);
                    CryptographicOperations.ZeroMemory(zeros);
                }
            }
            catch (IOException)
            {
                // Still attempt deletion; physical erasure cannot be guaranteed on SSDs or journaled filesystems.
            }

            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetPath(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 256) throw new ArgumentException("Secret key identifier is invalid.", nameof(key));
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Path.Combine(_directory, Convert.ToHexString(digest) + ".dpapi");
    }
}
