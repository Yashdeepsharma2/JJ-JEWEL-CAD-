using System.Management;
using System.Security.Cryptography;
using System.Text;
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
        // Incomplete collection must never accidentally grant access; the server requires >=2 IDs.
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
        var normalized = raw?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length < 4 || normalized.Length > 256) return;
        var compact = normalized.Replace("-", "").Replace(" ", "");
        if (compact.All(c => c == '0') || compact.All(c => c == 'F') ||
            normalized.Contains("TO BE FILLED", StringComparison.Ordinal) || normalized.Contains("DEFAULT", StringComparison.Ordinal) ||
            normalized is "UNKNOWN" or "NONE" or "NOT SPECIFIED" or "SYSTEM SERIAL NUMBER") return;
        values[kind] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("JJ-JEWEL:v3:" + kind + ":" + normalized)));
    }
}
