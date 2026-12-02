using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Security.Windows;

public sealed class WindowsDeviceIdentityService : IDeviceIdentityService
{
    private const string DeviceKey = "device.identity.v1";
    private readonly ISecretStore _secrets;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WindowsDeviceIdentityService(ISecretStore secrets) => _secrets = secrets;

    public async Task<DeviceInfo> GetCurrentDeviceAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var secret = await _secrets.ReadAsync(DeviceKey, cancellationToken).ConfigureAwait(false);
            if (secret is null)
            {
                secret = RandomNumberGenerator.GetBytes(24);
                await _secrets.SaveAsync(DeviceKey, secret, cancellationToken).ConfigureAwait(false);
            }

            string deviceId;
            try { deviceId = Convert.ToBase64String(secret); }
            finally { CryptographicOperations.ZeroMemory(secret); }

            var now = DateTimeOffset.UtcNow;
            return new DeviceInfo(deviceId, Environment.MachineName, "Windows", now, now);
        }
        finally { _gate.Release(); }
    }
}
