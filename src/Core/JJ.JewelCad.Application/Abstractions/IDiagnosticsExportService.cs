namespace JJ.JewelCad.Application.Abstractions;

public interface IDiagnosticsExportService
{
    public Task<string> ExportAsync(string destinationPath, CancellationToken cancellationToken);
}
