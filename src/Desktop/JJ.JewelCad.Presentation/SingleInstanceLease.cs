using System.IO;

namespace JJ.JewelCad.Presentation;

/// <summary>Per-user process lease. OS releases the exclusive handle on exit/crash; file existence is not ownership.</summary>
public sealed class SingleInstanceLease : IDisposable
{
    private readonly FileStream _stream;
    private SingleInstanceLease(FileStream stream) => _stream = stream;

    public static SingleInstanceLease? TryAcquire(string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("An absolute lease path is required.", nameof(path));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try { return new SingleInstanceLease(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)); }
        catch (IOException) when (File.Exists(path)) { return null; }
        // Permission/directory failures are not treated as a successful acquisition.
    }

    public void Dispose() => _stream.Dispose();
}
