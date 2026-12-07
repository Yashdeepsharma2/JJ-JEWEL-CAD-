using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Application.Abstractions;

public interface IApplicationSettingsService
{
    public Task<ApplicationSettings> LoadAsync(CancellationToken cancellationToken);
    public Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken);
}
