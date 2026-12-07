using System.Security;
using System.Text.Json;

namespace JJ.JewelCad.Customer;

public sealed record WindowPlacementState(
    double Width,
    double Height,
    double? Left,
    double? Top,
    bool IsMaximized,
    double ToolsPanelWidth,
    double AiPanelWidth,
    bool ShowToolsPanel,
    bool ShowAiPanel)
{
    public const double MinimumWidth = 960;
    public const double MinimumHeight = 650;

    public static WindowPlacementState Default { get; } = new(
        1440, 900, null, null, false, 252, 376, true, true);

    public bool IsValid =>
        IsFinite(Width) && Width is >= MinimumWidth and <= 8_000 &&
        IsFinite(Height) && Height is >= MinimumHeight and <= 6_000 &&
        (Left is null || IsFinite(Left.Value) && Math.Abs(Left.Value) <= 100_000) &&
        (Top is null || IsFinite(Top.Value) && Math.Abs(Top.Value) <= 100_000) &&
        IsFinite(ToolsPanelWidth) && ToolsPanelWidth is >= 210 and <= 480 &&
        IsFinite(AiPanelWidth) && AiPanelWidth is >= 300 and <= 560;

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}

public interface IWindowPlacementStore
{
    public Task<WindowPlacementState> LoadAsync(CancellationToken cancellationToken);
    public Task SaveAsync(WindowPlacementState placement, CancellationToken cancellationToken);
}

public sealed class JsonWindowPlacementStore : IWindowPlacementStore
{
    private const long MaximumSettingsBytes = 16 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        MaxDepth = 8
    };
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public JsonWindowPlacementStore()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("The per-user settings directory is unavailable.");
        _path = Path.Combine(root, "JJ-JEWEL-CAD", "window-layout.json");
    }

    public async Task<WindowPlacementState> LoadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(_path)) return WindowPlacementState.Default;
            var info = new FileInfo(_path);
            if (info.Length is <= 0 or > MaximumSettingsBytes) return WindowPlacementState.Default;

            await using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var placement = await JsonSerializer.DeserializeAsync<WindowPlacementState>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            return placement is { IsValid: true } ? placement : WindowPlacementState.Default;
        }
        catch (JsonException)
        {
            return WindowPlacementState.Default;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return WindowPlacementState.Default;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(WindowPlacementState placement, CancellationToken cancellationToken)
    {
        if (placement is null) throw new ArgumentNullException(nameof(placement));
        if (!placement.IsValid) throw new ArgumentOutOfRangeException(nameof(placement), "Window preferences are outside the supported range.");

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(directory);
            var temporaryPath = _path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                                 4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await JsonSerializer.SerializeAsync(stream, placement, JsonOptions, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                File.Move(temporaryPath, _path, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
