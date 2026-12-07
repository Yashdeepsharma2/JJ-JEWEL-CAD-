using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IDeviceIdentityService
{
    public Task<DeviceInfo> GetCurrentDeviceAsync(CancellationToken cancellationToken);
}
