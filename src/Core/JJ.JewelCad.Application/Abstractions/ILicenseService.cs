using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface ILicenseService
{
    Task<LicenseEntitlement?> GetCurrentEntitlementAsync(string userId, string deviceId, CancellationToken cancellationToken);
    Task<ServiceResult<LicenseEntitlement>> ActivateAsync(string activationCode, string deviceId, CancellationToken cancellationToken);
    Task<ServiceResult<bool>> RequestRevocationAsync(string entitlementId, CancellationToken cancellationToken);
}
