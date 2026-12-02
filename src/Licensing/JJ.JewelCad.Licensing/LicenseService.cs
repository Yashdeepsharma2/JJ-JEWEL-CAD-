using System.Security.Cryptography;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Microsoft.Extensions.Logging;

namespace JJ.JewelCad.Licensing;

public sealed class LicenseService : ILicenseService
{
    private readonly IEdgeFunctionClient _functions;
    private readonly IUserIdentityService _identity;
    private readonly IDeviceIdentityService _device;
    private readonly ISignedEntitlementVerifier _verifier;
    private readonly ILogger<LicenseService> _logger;

    public LicenseService(IEdgeFunctionClient functions, IUserIdentityService identity, IDeviceIdentityService device,
        ISignedEntitlementVerifier verifier, ILogger<LicenseService> logger)
    {
        _functions = functions;
        _identity = identity;
        _device = device;
        _verifier = verifier;
        _logger = logger;
    }

    public async Task<LicenseEntitlement?> GetCurrentEntitlementAsync(string userId, string deviceId, CancellationToken cancellationToken)
    {
        var identity = await _identity.GetCurrentAsync(cancellationToken).ConfigureAwait(false);
        if (identity is null || !string.Equals(identity.Subject, userId, StringComparison.Ordinal)) return null;
        var currentDevice = await _device.GetCurrentDeviceAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(currentDevice.DeviceId, deviceId, StringComparison.Ordinal)) return null;
        var response = await _functions.InvokeAsync<EntitlementQuery, SignedEntitlementResponse>(
            "license-status", new EntitlementQuery(identity.Subject, currentDevice.DeviceId), Guid.NewGuid().ToString("N"), cancellationToken).ConfigureAwait(false);
        if (response.SignedPayload is null) return null;
        var entitlement = VerifyBinding(response, identity.Subject, currentDevice.DeviceId);
        return entitlement.IsUsable(DateTimeOffset.UtcNow, currentDevice.DeviceId) ? entitlement : null;
    }

    public async Task<ServiceResult<LicenseEntitlement>> ActivateAsync(string activationCode, string deviceId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(activationCode) || activationCode.Length > 256)
            return ServiceResult<LicenseEntitlement>.Failure(new ServiceError("license.activation.invalid", "Activation code is invalid."));
        var user = await _identity.GetCurrentAsync(cancellationToken).ConfigureAwait(false);
        if (user is null) return ServiceResult<LicenseEntitlement>.Failure(new ServiceError("auth.required", "Sign in before activating a license."));
        var device = await _device.GetCurrentDeviceAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(device.DeviceId, deviceId, StringComparison.Ordinal))
            return ServiceResult<LicenseEntitlement>.Failure(new ServiceError("license.device.mismatch", "Activation request does not match the current device."));
        var response = await _functions.InvokeAsync<ActivationRequest, SignedEntitlementResponse>(
            "license-activate", new ActivationRequest(activationCode, device.DeviceId), Guid.NewGuid().ToString("N"), cancellationToken).ConfigureAwait(false);
        try
        {
            var entitlement = VerifyBinding(response, user.Subject, device.DeviceId);
            if (!entitlement.IsUsable(DateTimeOffset.UtcNow, device.DeviceId))
                return ServiceResult<LicenseEntitlement>.Failure(new ServiceError("license.entitlement.unusable", "The returned entitlement is not active for this device."));
            return ServiceResult<LicenseEntitlement>.Success(entitlement);
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidDataException or ArgumentException)
        {
            _logger.LogError("Server returned an invalid entitlement signature; activation rejected.");
            return ServiceResult<LicenseEntitlement>.Failure(new ServiceError("license.entitlement.invalid", "The server returned an invalid entitlement."));
        }
    }

    public async Task<ServiceResult<bool>> RequestRevocationAsync(string entitlementId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(entitlementId)) return ServiceResult<bool>.Failure(new ServiceError("license.id.required", "License ID is required."));
        var response = await _functions.InvokeAsync<RevocationRequest, RevocationResponse>(
            "license-revocation-request", new RevocationRequest(entitlementId), Guid.NewGuid().ToString("N"), cancellationToken).ConfigureAwait(false);
        return ServiceResult<bool>.Success(response.Accepted);
    }

    private LicenseEntitlement VerifyBinding(SignedEntitlementResponse response, string? expectedUser = null, string? expectedDevice = null)
    {
        if (string.IsNullOrWhiteSpace(response.SignedPayload) || string.IsNullOrWhiteSpace(response.Signature))
            throw new CryptographicException("Server response did not contain a signed entitlement.");
        var entitlement = _verifier.VerifyAndParse(response.SignedPayload, response.Signature);
        var user = expectedUser;
        var device = expectedDevice;
        if (user is null || device is null)
        {
            // The signed fields are authoritative only after cryptographic verification; callers still enforce current session/device.
            user = entitlement.UserId;
            device = entitlement.DeviceId;
        }

        if (!string.Equals(entitlement.UserId, user, StringComparison.Ordinal) || !string.Equals(entitlement.DeviceId, device, StringComparison.Ordinal))
            throw new CryptographicException("Entitlement is bound to a different user or device.");
        return entitlement;
    }

    private sealed record EntitlementQuery(string UserId, string DeviceId);
    private sealed record ActivationRequest(string ActivationCode, string DeviceId);
    private sealed record RevocationRequest(string EntitlementId);
    private sealed record RevocationResponse(bool Accepted);
    private sealed class SignedEntitlementResponse
    {
        public string? SignedPayload { get; set; }
        public string? Signature { get; set; }
    }
}
