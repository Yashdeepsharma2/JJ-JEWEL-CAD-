using System;
using System.IO;

namespace JJ.JewelCad.RhinoInside.Windows.Policy;

/// <summary>Local .3dm document paths only. Not a command, URL, plugin path or serialized type selector.</summary>
public static class WorkspacePathPolicy
{
    public const int MaximumPathLength = 240;

    public static string Validate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a .3dm file.");
        if (path.Length > MaximumPathLength) throw new ArgumentException("Path exceeds the supported length.");
        if (!string.Equals(path, path.Trim(), StringComparison.Ordinal))
            throw new ArgumentException("Leading/trailing whitespace is not accepted in document paths.");
        foreach (var character in path)
            if (char.IsControl(character)) throw new ArgumentException("Control characters in path.");
        if (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("Network/device paths are not supported in this experimental host.");
        // Independent of the test OS: permit only Windows drive-rooted local paths.
        if (path.Length < 4 || !char.IsLetter(path[0]) || path[1] != ':' ||
            (path[2] != '\\' && path[2] != '/'))
            throw new ArgumentException("Choose an absolute local Windows drive path.");
        if (path.IndexOf(':', 2) >= 0) throw new ArgumentException("Alternate data streams are not supported.");
        if (path.IndexOfAny(new[] { '*', '?', '"', '<', '>', '|' }) >= 0)
            throw new ArgumentException("Invalid document path characters.");
        var segments = path.Substring(3).Replace('\\', '/').Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment == "." || segment == "..")
                throw new ArgumentException("Empty or relative path segments are not accepted.");
            if (segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal))
                throw new ArgumentException("Ambiguous trailing dot/space in path.");
            var stem = segment.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                 stem[3] >= '1' && stem[3] <= '9'))
                throw new ArgumentException("Reserved Windows device name in path.");
        }
        if (!string.Equals(Path.GetExtension(path), ".3dm", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only .3dm documents are supported.");
        return path;
    }

    public static bool SameFile(string? first, string? second) =>
        first is not null && second is not null &&
        string.Equals(first.Replace('/', '\\'), second.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
}
