using System.Management;
using JJ.JewelCad.Application.Abstractions;

namespace JJ.JewelCad.Security.Windows;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class WindowsMachineIdentityService : IMachineIdentityService
{
    public Task<MachineIdentitySnapshot> ReadAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        Add(values, "windows", Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string);
        Add(values, "system", Query("Win32_ComputerSystemProduct", "UUID"));
        Add(values, "board", Query("Win32_BaseBoard", "SerialNumber"));
        if (!values.TryGetValue("windows", out var machine))
            throw new InvalidOperationException("Windows machine identity unavailable.");
        // Match server minimum before enrolling/storing credentials; do not fabricate missing hardware.
        if (values.Count < 2) throw new InvalidOperationException("At least two usable machine identity inputs are required. Contact support; no substitute ID was generated.");
        return new MachineIdentitySnapshot(machine, values);
    }, cancellationToken);

    private static string? Query(string table, string property)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(new ManagementScope("root\\cimv2"), new ObjectQuery($"SELECT {property} FROM {table}"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(3), ReturnImmediately = false });
            using var results = searcher.Get();
            foreach (ManagementObject item in results)
            {
                using (item) return item[property]?.ToString();
            }
        }
        catch (Exception exception) when (exception is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // Missing WMI identity is unknown, never replaced with a fabricated serial.
        }
        return null;
    }

    private static void Add(IDictionary<string, string> values, string kind, string? raw)
    {
        var hash = MachineFingerprintInput.Hash(kind, raw);
        if (hash is not null) values[kind] = hash;
    }
}
