using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Licensing;

/// <summary>Accountless machine licensing. The random device credential is never a public machine identifier.</summary>
public sealed class MachineLicenseClient : IDisposable
{
    private readonly IMachineIdentityService _hardware;
    private readonly ISecretStore _secrets;
    private readonly ISignedEntitlementVerifier _verifier;
    private readonly SupabaseOptions _deployment;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private const string BindingKey = "machine.license.binding.v3";

    public MachineLicenseClient(IMachineIdentityService hardware, ISecretStore secrets, ISignedEntitlementVerifier verifier, IOptions<SupabaseOptions> deployment)
    { _hardware = hardware; _secrets = secrets; _verifier = verifier; _deployment = deployment.Value; }

    public string? MachineId { get; private set; }
    public LicenseEntitlement? Current { get; private set; }
    public bool HasVerifiedPlan => Current is { } plan && MachineId is { } id && plan.IsUsable(DateTimeOffset.UtcNow, id);

    public async Task<LicenseEntitlement?> RequestAsync(string action, string? activationCode, CancellationToken cancellationToken)
    {
        try { return await SendCoreAsync(action, activationCode, cancellationToken).ConfigureAwait(false); }
        catch { Current = null; throw; }
    }

    private async Task<LicenseEntitlement?> SendCoreAsync(string action, string? activationCode, CancellationToken cancellationToken)
    {
        if (action is not ("license-status" or "license-activate" or "license-trial")) throw new ArgumentException("Invalid machine action.", nameof(action));
        var snapshot = await _hardware.ReadAsync(cancellationToken).ConfigureAwait(false);
        var binding = await Task.Run(() => LoadBinding(snapshot.MachineId, cancellationToken), cancellationToken).ConfigureAwait(false);
        MachineId = binding.DeviceId;
        using var request = new HttpRequestMessage(HttpMethod.Post, _deployment.ProjectUrl!.TrimEnd('/') + "/functions/v1/license-api");
        request.Headers.TryAddWithoutValidation("apikey", _deployment.PublicKey);
        request.Content = JsonContent.Create(new { action, body = new { deviceId = binding.DeviceId, deviceSecret = binding.Secret, fingerprints = snapshot.Fingerprints, activationCode } });
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Machine verification service unavailable; access remains locked.");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        var root = document.RootElement;
        if (root.TryGetProperty("error", out var error)) throw new InvalidOperationException(error.GetString() ?? "machine.rejected");
        if (root.TryGetProperty("machineId", out var canonical) && canonical.GetString() is { } canonicalId && canonicalId != binding.DeviceId)
        {
            if (canonicalId.Length != 64 || !canonicalId.All(c => char.IsAsciiHexDigitUpper(c) || char.IsAsciiDigit(c)))
                throw new CryptographicException("Invalid canonical machine binding.");
            binding = new Binding(canonicalId, binding.Secret);
            var encoded = JsonSerializer.SerializeToUtf8Bytes(binding);
            try { await _secrets.SaveAsync(BindingKey, encoded, cancellationToken).ConfigureAwait(false); }
            finally { CryptographicOperations.ZeroMemory(encoded); }
            MachineId = canonicalId;
        }
        if (!root.TryGetProperty("signedPayload", out var payload) || payload.ValueKind == JsonValueKind.Null) { Current = null; return null; }
        var plan = _verifier.VerifyAndParse(payload.GetString()!, root.GetProperty("signature").GetString()!);
        if (!string.Equals(plan.DeviceId, binding.DeviceId, StringComparison.Ordinal) || !plan.IsUsable(DateTimeOffset.UtcNow, binding.DeviceId))
            throw new CryptographicException("License does not match this machine.");
        Current = plan;
        return plan;
    }

    private Binding LoadBinding(string initialId, CancellationToken cancellationToken)
    {
        using var mutex = new Mutex(false, @"Local\JJ-JEWEL-machine-binding-v3");
        var acquired = false;
        try
        {
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("Another instance is preparing machine licensing. Retry shortly.");
            byte[]? bytes;
            try { bytes = _secrets.ReadAsync(BindingKey, cancellationToken).GetAwaiter().GetResult(); }
            catch (InvalidOperationException exception) when (exception.InnerException is CryptographicException)
            {
                // OS/profile migration made the old DPAPI credential unreadable. A fresh local proof
                // does not grant access: server hardware history still requires explicit Owner recovery.
                bytes = null;
            }
            if (bytes is not null)
            {
                try { return JsonSerializer.Deserialize<Binding>(bytes) ?? throw new InvalidDataException("Invalid device binding."); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
            var secret = RandomNumberGenerator.GetBytes(32);
            try
            {
                var binding = new Binding(initialId, Convert.ToBase64String(secret));
                var encoded = JsonSerializer.SerializeToUtf8Bytes(binding);
                try { _secrets.SaveAsync(BindingKey, encoded, cancellationToken).GetAwaiter().GetResult(); }
                finally { CryptographicOperations.ZeroMemory(encoded); }
                return binding;
            }
            finally { CryptographicOperations.ZeroMemory(secret); }
        }
        finally { if (acquired) mutex.ReleaseMutex(); }
    }

    public static string FormatIst(DateTimeOffset value) =>
        TimeZoneInfo.ConvertTime(value, TimeZoneInfo.FindSystemTimeZoneById("India Standard Time")).ToString("dd MMM yyyy HH:mm:ss 'IST'", System.Globalization.CultureInfo.InvariantCulture);

    public void Dispose() => _http.Dispose();
    private sealed record Binding(string DeviceId, string Secret);
}
