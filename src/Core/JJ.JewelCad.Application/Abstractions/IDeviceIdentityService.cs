using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IDeviceIdentityService
{
    Task<DeviceInfo> GetCurrentDeviceAsync(CancellationToken cancellationToken);
}
