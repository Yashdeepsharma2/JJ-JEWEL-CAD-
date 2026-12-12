using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Licensing;

/// <summary>Accountless proof, request-bound signatures and process-only short leases. Failure locks licensed operations, not the workspace.</summary>
public sealed class MachineLicenseClient : IDisposable
{
    private readonly IMachineIdentityService _hardware;
    private readonly ISecretStore _secrets;
    private readonly ISignedEntitlementVerifier _verifier;
    private readonly SupabaseOptions _deployment;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly object _state = new();
    private bool _disposed;
    private readonly SemaphoreSlim _serial = new(1, 1);
    private readonly MachineLeaseClock _lease = new();
    private const string BindingKey = "machine.license.binding.v3";
    private const string ClockKey = "machine.license.trusted-clock.v1";
    private static readonly JsonSerializerOptions Strict = new() { MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public MachineLicenseClient(IMachineIdentityService hardware, ISecretStore secrets, ISignedEntitlementVerifier verifier, IOptions<SupabaseOptions> deployment, HttpClient? http = null)
    { _hardware = hardware; _secrets = secrets; _verifier = verifier; _deployment = deployment.Value; _ownsHttp = http is null; _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(25) }; }

    public string? MachineId { get; private set; }
    public LicenseEntitlement? Current { get; private set; }
    public string LastOutcome { get; private set; } = "NotChecked";
    public DateTimeOffset? LastTrustedServerTime { get; private set; }
    public bool IsChecking => _serial.CurrentCount == 0;
    public bool HasVerifiedPlan { get { lock (_state) return !_disposed && _lease.IsUsable(MachineId); } }

    public async Task<LicenseEntitlement?> RequestAsync(string action, string? activationCode, CancellationToken cancellationToken)
    {
        await _serial.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_state) { ObjectDisposedException.ThrowIf(_disposed, this); Current = null; _lease.Clear(); LastOutcome = "Checking"; }
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); bounded.CancelAfter(TimeSpan.FromSeconds(25));
            return await SendCoreAsync(action, activationCode, bounded.Token).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Current = null; _lease.Clear();
            LastOutcome = e is OperationCanceledException ? "CancelledOrTimedOut" : e is CryptographicException or JsonException or InvalidDataException or FormatException ? "InvalidEvidence" : "UnavailableOrRejected";
            throw;
        }
        finally { _serial.Release(); }
    }

    private async Task<LicenseEntitlement?> SendCoreAsync(string action, string? activationCode, CancellationToken token)
    {
        if (action is not ("license-status" or "license-activate" or "license-trial")) throw new ArgumentException("Invalid machine action.", nameof(action));
        if (action == "license-activate" && (activationCode is null || !System.Text.RegularExpressions.Regex.IsMatch(activationCode, "^JJ-[A-F0-9]{48}$"))) throw new InvalidOperationException("key.invalid");
        var snapshot = await _hardware.ReadAsync(token).ConfigureAwait(false);
        var binding = await Task.Run(() => LoadBinding(snapshot.MachineId, token), token).ConfigureAwait(false);
        MachineId = binding.DeviceId;
        var trusted = await ReadTrustedClockAsync(token).ConfigureAwait(false);
        if (trusted is not null && DateTimeOffset.UtcNow.AddSeconds(30) < trusted.ServerTime) throw new CryptographicException("Clock precedes protected server evidence. Correct the clock and verify online; no trial/credential reset.");
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        using var request = new HttpRequestMessage(HttpMethod.Post, _deployment.ProjectUrl!.TrimEnd('/') + "/functions/v1/license-api");
        request.Headers.TryAddWithoutValidation("apikey", _deployment.PublicKey);
        request.Content = JsonContent.Create(new { action, body = new { deviceId = binding.DeviceId, deviceSecret = binding.Secret, fingerprints = snapshot.Fingerprints, activationCode, requestNonce = nonce } });
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Machine verification unavailable; access remains locked.");
        using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var bytes = new MemoryStream(); var block = new byte[4096]; int count;
        while ((count = await input.ReadAsync(block.AsMemory(), token).ConfigureAwait(false)) != 0)
        {
            if (bytes.Length + count > 16384) throw new InvalidDataException("Machine response exceeds byte budget.");
            bytes.Write(block, 0, count);
        }
        using var document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) throw new InvalidDataException("Ambiguous machine response.");
        if (root.TryGetProperty("error", out var error)) throw new InvalidOperationException(error.GetString() ?? "machine.rejected");
        if (!root.TryGetProperty("signedPayload", out var payload) || payload.ValueKind == JsonValueKind.Null) { LastOutcome = "NoActivePlan"; return null; }
        var plan = _verifier.VerifyAndParse(payload.GetString()!, root.GetProperty("signature").GetString()!, nonce);
        var canonicalId = root.TryGetProperty("machineId", out var canonical) && canonical.ValueKind == JsonValueKind.String ? canonical.GetString()! : binding.DeviceId;
        if (plan.DeviceId != canonicalId || !plan.IsUsable(DateTimeOffset.UtcNow, canonicalId) || trusted is not null && (trusted.DeviceId != canonicalId || plan.IssuedAt < trusted.ServerTime)) throw new CryptographicException("Entitlement binding/server time mismatch.");
        // Never persist an unsigned canonical ID before verifying the full signed response and request nonce.
        if (canonicalId != binding.DeviceId) await SaveProtectedAsync(BindingKey, new Binding(canonicalId, binding.Secret), token).ConfigureAwait(false);
        await SaveProtectedAsync(ClockKey, new TrustedClock(1, canonicalId, plan.IssuedAt), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        lock (_state)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            MachineId = canonicalId; LastTrustedServerTime = plan.IssuedAt; _lease.Accept(plan); Current = plan; LastOutcome = "Verified";
        }
        return plan;
    }

    private async Task<TrustedClock?> ReadTrustedClockAsync(CancellationToken token)
    {
        var bytes = await _secrets.ReadAsync(ClockKey, token).ConfigureAwait(false);
        if (bytes is null) return null; // Removing local state never grants access: fresh signed online verification is still mandatory.
        try
        {
            if (bytes.Length > 4096) throw new InvalidDataException("Protected clock record exceeds bounds.");
            var clock = JsonSerializer.Deserialize<TrustedClock>(bytes, Strict) ?? throw new InvalidDataException("Invalid protected clock record.");
            if (clock.Schema != 1 || clock.ServerTime == default || !ValidId(clock.DeviceId)) throw new InvalidDataException("Invalid protected clock record.");
            return clock;
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    private async Task SaveProtectedAsync<T>(string key, T value, CancellationToken token)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        try { await _secrets.SaveAsync(key, bytes, token).ConfigureAwait(false); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    private Binding LoadBinding(string initialId, CancellationToken token)
    {
        if (!ValidId(initialId)) throw new InvalidDataException("Invalid machine identity.");
        using var mutex = new Mutex(false, @"Local\JJ-JEWEL-machine-binding-v3"); bool acquired = false;
        try
        {
            try { acquired = mutex.WaitOne(TimeSpan.FromSeconds(10)); } catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) throw new IOException("Another instance is preparing machine licensing. Retry shortly.");
            byte[]? bytes;
            try { bytes = _secrets.ReadAsync(BindingKey, token).GetAwaiter().GetResult(); }
            catch (InvalidOperationException e) when (e.InnerException is CryptographicException) { bytes = null; } // Still needs explicit server Owner recovery.
            if (bytes is not null)
            {
                try
                {
                    if (bytes.Length > 4096) throw new InvalidDataException("Device binding exceeds bounds.");
                    var result = JsonSerializer.Deserialize<Binding>(bytes, Strict) ?? throw new InvalidDataException("Invalid device binding.");
                    if (!ValidId(result.DeviceId) || result.Secret is null || result.Secret.Length != 44) throw new InvalidDataException("Invalid device binding.");
                    var proof = Convert.FromBase64String(result.Secret);
                    try { if (proof.Length != 32) throw new InvalidDataException("Invalid device proof."); } finally { CryptographicOperations.ZeroMemory(proof); }
                    return result;
                }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
            var secret = RandomNumberGenerator.GetBytes(32);
            try
            {
                var binding = new Binding(initialId, Convert.ToBase64String(secret));
                SaveProtectedAsync(BindingKey, binding, token).GetAwaiter().GetResult(); return binding;
            }
            finally { CryptographicOperations.ZeroMemory(secret); }
        }
        finally { if (acquired) mutex.ReleaseMutex(); }
    }
    private static bool ValidId(string? value) => value is { Length: 64 } && value.All(c => char.IsAsciiHexDigitUpper(c) || char.IsAsciiDigit(c));
    public static string FormatIst(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, TimeZoneInfo.FindSystemTimeZoneById("India Standard Time")).ToString("dd MMM yyyy HH:mm:ss 'IST'", System.Globalization.CultureInfo.InvariantCulture);
    public void Dispose() { lock (_state) { _disposed = true; Current = null; _lease.Clear(); } if (_ownsHttp) _http.Dispose(); }
    private sealed record Binding(string DeviceId, string Secret);
    private sealed record TrustedClock(int Schema, string DeviceId, DateTimeOffset ServerTime);
}
