namespace JJ.JewelCad.Application.Abstractions;

public interface IDiagnosticsExportService
{
    Task<string> ExportAsync(string destinationPath, CancellationToken cancellationToken);
}
