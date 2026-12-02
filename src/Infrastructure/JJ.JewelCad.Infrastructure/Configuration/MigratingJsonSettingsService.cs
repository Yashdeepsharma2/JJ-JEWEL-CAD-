using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain;

namespace JJ.JewelCad.Infrastructure.Configuration;

public sealed class MigratingJsonSettingsService : IApplicationSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        MaxDepth = 16
    };
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public MigratingJsonSettingsService(string path) =>
        _path = string.IsNullOrWhiteSpace(path) ? throw new ArgumentException("Settings path is required.", nameof(path)) : Path.GetFullPath(path);

    public async Task<ApplicationSettings> LoadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_path)) return Defaults();
            try
            {
                await using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                using var document = await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 16 }, cancellationToken).ConfigureAwait(false);
                var root = document.RootElement;
                var version = ReadInt(root, "schemaVersion", 0);
                if (version > ApplicationSettings.CurrentSchemaVersion)
                {
                    throw new InvalidDataException("Settings were created by a newer application version.");
                }

                var migrated = Migrate(root, version);
                if (version != ApplicationSettings.CurrentSchemaVersion)
                {
                    await SaveCoreAsync(migrated, cancellationToken).ConfigureAwait(false);
                }

                return migrated;
            }
            catch (JsonException)
            {
                PreserveCorruptFile();
                return Defaults();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { await SaveCoreAsync(settings, cancellationToken).ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    private async Task SaveCoreAsync(ApplicationSettings settings, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        var temporary = _path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, settings, JsonOptions, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, _path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
        }
    }

    private static ApplicationSettings Migrate(JsonElement root, int version)
    {
        if (version is < 0 or > ApplicationSettings.CurrentSchemaVersion)
        {
            throw new InvalidDataException("Settings schema version is unsupported.");
        }

        // Version 0 was the original unversioned file: only safe UI preferences are migrated.
        var theme = ReadString(root, "theme") ?? "System";
        var units = ReadString(root, "measurementUnit") ?? ReadString(root, "units") ?? "Millimeters";
        var provider = ReadString(root, "preferredProviderId");
        return new ApplicationSettings(ApplicationSettings.CurrentSchemaVersion, theme, units, provider);
    }

    private void PreserveCorruptFile()
    {
        try
        {
            var backup = _path + ".corrupt-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff");
            File.Move(_path, backup, overwrite: false);
        }
        catch { /* Preserve app startup even if the corrupt file cannot be moved. */ }
    }

    private static int ReadInt(JsonElement root, string name, int fallback) =>
        TryProperty(root, name, out var value) && value.TryGetInt32(out var result) ? result : fallback;

    private static string? ReadString(JsonElement root, string name) =>
        TryProperty(root, name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryProperty(JsonElement root, string name, out JsonElement value)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static ApplicationSettings Defaults() => new(ApplicationSettings.CurrentSchemaVersion, "System", "Millimeters", null);
}
