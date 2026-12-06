using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record SnapshotFile(string Path, long Bytes, string Sha256);
public sealed record ProjectSnapshotManifest(int Schema, Guid ProjectId, Guid SnapshotId,
    string Name, DateTimeOffset CreatedAt, string DocumentPath, SnapshotFile[] Files);

/// <summary>
/// Immutable local snapshots of CLOSED or externally quiesced project files. This service cannot lock a live
/// Rhino document. The caller must coordinate saving on Rhino's UI thread before invoking it.
/// Hash integrity establishes byte preservation, NOT that Rhino can reopen a document.
/// No ZIP extraction, cloud synchronization, current-document replacement, or retention deletion is performed.
/// </summary>
public sealed class ProjectSnapshotStore
{
    public const string ManifestName = "snapshot.json";
    public const long MaximumManifestBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, MaxDepth = 16 };

    public ProjectSnapshotManifest Create(string projectRoot, CadProject project, string destination, string name)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
            throw new ArgumentException("A snapshot name of 1–120 characters is required.", nameof(name));
        var root = RequireDirectory(projectRoot);
        var paths = new[] { project.DocumentPath }.Concat(project.Assets.Select(a => a.RelativePath)).ToArray();
        if (paths.Any(p => (p.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) || p.Equals(ProjectMetadataFile.FileName, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("An asset collides with the snapshot manifest.");
        return Publish(destination, stage =>
        {
            var records = new List<SnapshotFile>();
            foreach (var path in paths)
            {
                var source = Resolve(root, path);
                if (!File.Exists(source))
                    throw new FileNotFoundException("Snapshot refused: linked project file is missing.", source);
                var target = Resolve(stage, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                // FileShare.Read refuses writers on Windows. Hash both sides while retaining the source handle.
                using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length == 0) throw new InvalidDataException($"Empty project file: {path}");
                using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                    output.Flush(flushToDisk: true);
                }
                input.Position = 0;
                var original = Convert.ToHexString(SHA256.HashData(input));
                var record = Inspect(stage, path);
                if (original != record.Sha256 || input.Length != record.Bytes)
                    throw new IOException($"Source changed or copy failed: {path}");
                records.Add(record);
            }
            ProjectMetadataFile.Create(Path.Combine(stage, ProjectMetadataFile.FileName), project);
            records.Add(Inspect(stage, ProjectMetadataFile.FileName));
            var manifest = new ProjectSnapshotManifest(1, project.Id, Guid.NewGuid(), name.Trim(),
                DateTimeOffset.UtcNow, project.DocumentPath, records.ToArray());
            using (var output = new FileStream(Path.Combine(stage, ManifestName), FileMode.CreateNew,
                       FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, manifest, Options);
                output.Flush(flushToDisk: true);
            }
            Verify(stage);
            return manifest;
        });
    }

    public ProjectSnapshotManifest Verify(string snapshotRoot)
    {
        var root = RequireDirectory(snapshotRoot);
        var path = Resolve(root, ManifestName);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length == 0 || input.Length > MaximumManifestBytes)
            throw new InvalidDataException("Invalid snapshot manifest size.");
        var manifest = JsonSerializer.Deserialize<ProjectSnapshotManifest>(input, Options)
            ?? throw new InvalidDataException("Missing snapshot manifest.");
        if (manifest.Schema != 1 || manifest.ProjectId == Guid.Empty || manifest.SnapshotId == Guid.Empty ||
            manifest.CreatedAt == default || string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 120 ||
            manifest.Files is null || manifest.Files.Length == 0 || manifest.Files.Length > CadProject.MaximumAssets + 2)
            throw new InvalidDataException("Invalid snapshot schema or fields.");
        ProjectPaths.RequireRelativeFile(manifest.DocumentPath);
        if (!manifest.DocumentPath.EndsWith(".3dm", StringComparison.OrdinalIgnoreCase) ||
            !manifest.Files.Any(f => f is not null && f.Path == manifest.DocumentPath))
            throw new InvalidDataException("Snapshot has no native Rhino document.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            if (file is null || !seen.Add(file.Path) || file.Path.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) ||
                file.Bytes <= 0 || file.Sha256 is null || file.Sha256.Length != 64)
                throw new InvalidDataException("Invalid or duplicate snapshot file record.");
            var actual = Inspect(root, file.Path);
            if (actual.Bytes != file.Bytes || !string.Equals(actual.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Snapshot integrity failed: {file.Path}");
        }
        var project = ProjectMetadataFile.Load(Resolve(root, ProjectMetadataFile.FileName));
        var expected = new[] { project.DocumentPath, ProjectMetadataFile.FileName }
            .Concat(project.Assets.Select(a => a.RelativePath));
        if (project.Id != manifest.ProjectId || project.DocumentPath != manifest.DocumentPath ||
            !seen.SetEquals(expected))
            throw new InvalidDataException("Snapshot metadata and file inventory disagree.");
        return manifest;
    }

    /// <summary>Restore only into a NEW folder. Caller explicitly opens the restored .3dm after verification.</summary>
    public ProjectSnapshotManifest RestoreCopy(string snapshotRoot, string destination, Guid expectedProjectId)
    {
        var manifest = Verify(snapshotRoot);
        if (manifest.ProjectId != expectedProjectId)
            throw new InvalidDataException("Snapshot belongs to another project.");
        var root = RequireDirectory(snapshotRoot);
        return Publish(destination, stage =>
        {
            foreach (var file in manifest.Files)
            {
                var target = Resolve(stage, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = new FileStream(Resolve(root, file.Path), FileMode.Open, FileAccess.Read, FileShare.Read);
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                input.CopyTo(output);
                output.Flush(flushToDisk: true);
            }
            using (var output = new FileStream(Path.Combine(stage, ManifestName), FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(output, manifest, Options);
                output.Flush(flushToDisk: true);
            }
            return Verify(stage);
        });
    }

    private static T Publish<T>(string destination, Func<string, T> write)
    {
        var target = Path.GetFullPath(destination);
        if (Directory.Exists(target) || File.Exists(target))
            throw new IOException("Destination already exists; existing versions are never replaced.");
        var parent = RequireDirectory(Path.GetDirectoryName(target)!);
        var stage = Path.Combine(parent, ".jj-stage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        // Failed staging folders remain quarantined, never published as versions. Do not recursively
        // delete paths another process could have replaced with links.
        var result = write(stage);
        Directory.Move(stage, target); // same parent/volume; no overwrite
        return result;
    }

    private static SnapshotFile Inspect(string root, string relativePath)
    {
        using var stream = new FileStream(Resolve(root, relativePath), FileMode.Open, FileAccess.Read, FileShare.Read);
        return new SnapshotFile(relativePath, stream.Length, Convert.ToHexString(SHA256.HashData(stream)));
    }

    private static string RequireDirectory(string path)
    {
        var full = Path.GetFullPath(path);
        var info = new DirectoryInfo(full);
        if (!info.Exists) throw new DirectoryNotFoundException(full);
        for (DirectoryInfo? current = info; current is not null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked/reparse-point directories are not supported for project snapshots.");
        return full;
    }

    private static string Resolve(string root, string relativePath)
    {
        var safe = ProjectPaths.RequireRelativeFile(relativePath);
        var current = root;
        foreach (var part in safe.Split('/'))
        {
            current = Path.Combine(current, part);
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked/reparse-point project files are refused.");
        }
        return current;
    }
}
