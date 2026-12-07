using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Security.Windows;

public sealed class WindowsDeviceIdentityService : IDeviceIdentityService
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WindowsDeviceIdentityService(ISecretStore secrets) { _ = secrets; }

    public async Task<DeviceInfo> GetCurrentDeviceAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Stable across app reinstall and Windows users. Not a hardware attestation:
            // Windows reinstall/cloning or a hostile local administrator can change MachineGuid.
            var machineGuid = Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string;
            if (!Guid.TryParse(machineGuid, out var machine))
                throw new InvalidOperationException("A stable Windows machine identity is unavailable.");
            var deviceId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("JJ-JEWEL-CAD:v2:" + machine.ToString("D"))));

            var now = DateTimeOffset.UtcNow;
            return new DeviceInfo(deviceId, Environment.MachineName, "Windows", now, now);
        }
        finally { _gate.Release(); }
    }
}
