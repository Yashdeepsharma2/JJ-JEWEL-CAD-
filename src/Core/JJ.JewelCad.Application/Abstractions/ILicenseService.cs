using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface ILicenseService
{
    public Task<LicenseEntitlement?> GetCurrentEntitlementAsync(string userId, string deviceId, CancellationToken cancellationToken);
    public Task<ServiceResult<LicenseEntitlement>> ActivateAsync(string activationCode, string deviceId, CancellationToken cancellationToken);
    public Task<ServiceResult<bool>> RequestRevocationAsync(string entitlementId, CancellationToken cancellationToken);
}
