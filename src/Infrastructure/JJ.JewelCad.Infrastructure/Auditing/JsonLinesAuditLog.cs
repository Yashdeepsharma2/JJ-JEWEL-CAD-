using System.Text;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Infrastructure.Auditing;

public sealed class JsonLinesAuditLog : IAuditLog
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _directory;
    private readonly long _maximumFileBytes;
    private readonly int _retentionDays;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonLinesAuditLog(IOptions<DiagnosticOptions> options, IApplicationConfiguration configuration)
    {
        var settings = options?.Value ?? throw new ArgumentNullException(nameof(options));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));
        var applicationName = Sanitize(configuration.ApplicationName);
        var root = string.IsNullOrWhiteSpace(settings.LogDirectory)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : Path.GetFullPath(settings.LogDirectory);
        if (string.IsNullOrWhiteSpace(root)) root = Path.GetTempPath();
        _directory = Path.Combine(root, "JJ-JEWEL-CAD", applicationName, "Audit");
        _maximumFileBytes = Math.Clamp(settings.MaximumLogFileBytes, 65_536, 100L * 1024 * 1024);
        _retentionDays = Math.Clamp(settings.RetentionDays, 1, 365);
    }

    public async Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        if (auditEvent is null) throw new ArgumentNullException(nameof(auditEvent));
        var line = JsonSerializer.Serialize(auditEvent, JsonOptions) + "\n";
        var lineBytes = Encoding.UTF8.GetByteCount(line);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_directory);
            DeleteExpiredFiles();
            var path = SelectLogPath(lineBytes);
            await using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read,
                4096, FileOptions.Asynchronous | FileOptions.WriteThrough);
            var bytes = Encoding.UTF8.GetBytes(line);
            try { await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false); }
            finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { _gate.Release(); }
    }

    private string SelectLogPath(int incomingBytes)
    {
        var date = DateTime.UtcNow.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        for (var index = 0; index < 1000; index++)
        {
            var path = Path.Combine(_directory, $"audit-{date}-{index:000}.jsonl");
            if (!File.Exists(path) || new FileInfo(path).Length + incomingBytes <= _maximumFileBytes) return path;
        }

        throw new IOException("No audit log file is available within the configured rotation limit.");
    }

    private void DeleteExpiredFiles()
    {
        var threshold = DateTime.UtcNow.AddDays(-_retentionDays);
        foreach (var path in Directory.EnumerateFiles(_directory, "audit-*.jsonl"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(path) < threshold) File.Delete(path);
            }
            catch (IOException) { /* Retention cleanup is best-effort; writes remain auditable. */ }
            catch (UnauthorizedAccessException) { /* A protected old log is left intact. */ }
        }
    }

    private static string Sanitize(string value)
    {
        var safe = string.Concat((value ?? string.Empty).Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        return string.IsNullOrWhiteSpace(safe) ? "JJ-JEWEL-CAD" : safe;
    }
}
