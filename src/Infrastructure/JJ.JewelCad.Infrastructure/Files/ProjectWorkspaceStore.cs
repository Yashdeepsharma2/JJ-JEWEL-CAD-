using JJ.JewelCad.Domain.Projects;

namespace JJ.JewelCad.Infrastructure.Files;

public sealed record LocalProjectEntry(string MetadataPath, CadProject Project, string Sha256);
public enum ProjectLinkState { Available, Missing, Refused }
public sealed record ProjectLinkCheck(string Id, string RelativePath, bool Required, ProjectLinkState State);
public sealed record ProjectLinkReview(ProjectLinkCheck[] Links)
{
    public int MissingRequired => Links.Count(l => l.Required && l.State == ProjectLinkState.Missing);
    public int Refused => Links.Count(l => l.State == ProjectLinkState.Refused);
}

public sealed record LocalProjectScan(LocalProjectEntry[] Entries, int Refused, bool Truncated);

/// <summary>Explicitly selected local directory only. No recursive scan, cloud upload, document opening or approval restore.</summary>
public static class ProjectWorkspaceStore
{
    public const int MaximumFolders = 256;
    public static LocalProjectEntry Read(string metadataPath, string owner)
    {
        RequireDirectory(Path.GetDirectoryName(Path.GetFullPath(metadataPath))!);
        var hash = ProjectMetadataFile.Fingerprint(metadataPath);
        var project = ProjectMetadataFile.Load(metadataPath);
        if (project.OwnerId != owner) throw new UnauthorizedAccessException("Project owner does not match this machine.");
        if (hash != ProjectMetadataFile.Fingerprint(metadataPath)) throw new IOException("Project changed while loading.");
        return new LocalProjectEntry(Path.GetFullPath(metadataPath), project, hash);
    }
    public static LocalProjectScan Scan(string root, ProjectQuery query, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        root = RequireDirectory(root);
        var entries = new List<LocalProjectEntry>(); int refused = 0; bool truncated = false;
        void Inspect(string directory)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                RequireDirectory(directory);
                var path = Path.Combine(directory, ProjectMetadataFile.FileName);
                if (File.Exists(path)) entries.Add(Read(path, query.OwnerId));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or JJ.JewelCad.Domain.DomainValidationException) { refused++; }
        }
        Inspect(root);
        int count = 0;
        // Enumerate rather than materialize an unbounded directory listing. Reparse children are never entered.
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            token.ThrowIfCancellationRequested();
            if (++count > MaximumFolders) { truncated = true; break; }
            if (Path.GetFileName(directory).StartsWith(".jj-stage-", StringComparison.OrdinalIgnoreCase)) continue;
            Inspect(directory);
        }
        var selected = query.Apply(entries.Select(e => e.Project)).Select(p => p.Id).ToHashSet();
        // Duplicate IDs indicate copied rather than independent projects; do not silently select one path as canonical.
        var duplicates = entries.GroupBy(e => e.Project.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        refused += entries.Count(e => duplicates.Contains(e.Project.Id));
        var rows = entries.Where(e => selected.Contains(e.Project.Id) && !duplicates.Contains(e.Project.Id)).ToDictionary(e => e.Project.Id);
        return new LocalProjectScan(query.Apply(rows.Values.Select(e => e.Project)).Select(p => rows[p.Id]).ToArray(), refused, truncated);
    }
    /// <summary>Observe link availability without reading file contents. Not a CAD/content/backup validity check.</summary>
    public static ProjectLinkReview ReviewLinks(LocalProjectEntry entry, string owner, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var current = Unchanged(entry, owner);
        var root = Path.GetDirectoryName(current.MetadataPath)!;
        var links = new List<ProjectLinkCheck>();
        void Inspect(string id, string relative, bool required)
        {
            token.ThrowIfCancellationRequested();
            ProjectLinkState state;
            try { RequireFile(root, relative); state = ProjectLinkState.Available; }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { state = ProjectLinkState.Missing; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JJ.JewelCad.Domain.DomainValidationException)
            { state = ProjectLinkState.Refused; }
            links.Add(new ProjectLinkCheck(id, relative, required, state));
        }
        Inspect("native-document", current.Project.DocumentPath, true);
        foreach (var asset in current.Project.Assets) Inspect(asset.Id, asset.RelativePath, asset.Required);
        token.ThrowIfCancellationRequested();
        // Never publish a report belonging to metadata that changed during its bounded traversal.
        Unchanged(current, owner);
        return new ProjectLinkReview(links.ToArray());
    }

    public static string RequireFile(string root, string relative)
    {
        var current = RequireDirectory(root);
        var parts = ProjectPaths.RequireRelativeFile(relative).Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith(".jj-stage-", StringComparison.OrdinalIgnoreCase)) throw new IOException("Quarantined staging sources refused.");
            current = Path.Combine(current, parts[i]);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked project sources refused.");
            if (i < parts.Length - 1 && !Directory.Exists(current)) throw new IOException("Expected project source directory.");
        }
        if (Directory.Exists(current)) throw new IOException("Expected a project file, not a directory.");
        if (!File.Exists(current)) throw new FileNotFoundException("Project source file is missing.");
        return current;
    }
    public static string RelativeExistingFile(string root, string file)
    {
        root = RequireDirectory(root);
        var relative = ProjectPaths.RequireRelativeFile(Path.GetRelativePath(root, Path.GetFullPath(file)));
        RequireFile(root, relative);
        return relative;
    }
    /// <summary>Explicit local metadata edit. Preserves native document/asset identity and never opens source files.</summary>
    public static LocalProjectEntry EditDetails(LocalProjectEntry entry, string owner, string name,
        JewelleryCategory category, string customCategoryName, string description, IEnumerable<string> tags,
        string clientReference, string collection, bool archived, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var current = Unchanged(entry, owner);
        var p = current.Project;
        var replacement = new CadProject(p.Id, p.OwnerId, name, p.DocumentPath, p.CreatedAt, Now(p), category,
            description, tags, p.Assets, clientReference, collection, archived, customCategoryName);
        token.ThrowIfCancellationRequested();
        return Save(current, replacement);
    }

    public static LocalProjectEntry RelinkDocument(LocalProjectEntry entry, string owner, string file)
    {
        var current = Unchanged(entry, owner);
        var relative = RelativeExistingFile(Path.GetDirectoryName(entry.MetadataPath)!, file);
        var p = current.Project;
        return Save(current, new CadProject(p.Id, p.OwnerId, p.Name, relative, p.CreatedAt, Now(p), p.Category,
            p.Description, p.Tags, p.Assets, p.ClientReference, p.Collection, p.Archived, p.CustomCategoryName));
    }
    public static LocalProjectEntry Associate(LocalProjectEntry entry, string owner, string file, ProjectAssetKind kind)
    {
        var current = Unchanged(entry, owner);
        var relative = RelativeExistingFile(Path.GetDirectoryName(entry.MetadataPath)!, file);
        var p = current.Project;
        var asset = new ProjectAssetReference(Guid.NewGuid().ToString("N"), kind, relative);
        return Save(current, new CadProject(p.Id, p.OwnerId, p.Name, p.DocumentPath, p.CreatedAt, Now(p), p.Category,
            p.Description, p.Tags, p.Assets.Append(asset), p.ClientReference, p.Collection, p.Archived, p.CustomCategoryName));
    }
    /// <summary>Relink one observed asset to an existing in-project file, without moving/importing bytes.
    /// Preserves the exact asset ID, kind, required flag and ordering; no content-equivalence claim.</summary>
    public static LocalProjectEntry RelinkAsset(LocalProjectEntry entry, string owner, string assetId, string file,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var current = Unchanged(entry, owner);
        var p = current.Project;
        if (p.Archived) throw new InvalidDataException("Unarchive the project before changing asset links.");
        var observed = p.Assets.SingleOrDefault(a => string.Equals(a.Id, assetId, StringComparison.Ordinal))
            ?? throw new InvalidDataException("Select an exact existing asset identity.");
        var relative = RelativeExistingFile(Path.GetDirectoryName(current.MetadataPath)!, file);
        var full = Path.GetFullPath(file);
        var leaf = Path.GetFileName(full);
        if (string.Equals(full, current.MetadataPath, StringComparison.OrdinalIgnoreCase) ||
            leaf.EndsWith(".jjlock", StringComparison.OrdinalIgnoreCase) ||
            leaf.StartsWith(".jj-edit-", StringComparison.OrdinalIgnoreCase) ||
            leaf.StartsWith(".jj-metadata-", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Project metadata, locks and temporary publication files are not assets.");
        if (string.Equals(relative, observed.RelativePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a different asset path; no metadata change was made.");
        // CadProject rejects collision with the native document or another asset, case-insensitively.
        var assets = p.Assets.Select(a => string.Equals(a.Id, observed.Id, StringComparison.Ordinal)
            ? new ProjectAssetReference(a.Id, a.Kind, relative, a.Required) : a);
        var replacement = new CadProject(p.Id, p.OwnerId, p.Name, p.DocumentPath, p.CreatedAt, Now(p), p.Category,
            p.Description, p.Tags, assets, p.ClientReference, p.Collection, p.Archived, p.CustomCategoryName);
        token.ThrowIfCancellationRequested();
        return Save(current, replacement);
    }

    /// <summary>Explicitly change only required-file tracking, not content validity or snapshot completeness.</summary>
    public static LocalProjectEntry SetAssetRequired(LocalProjectEntry entry, string owner, string assetId, bool required,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var current = Unchanged(entry, owner);
        var p = current.Project;
        if (p.Archived) throw new InvalidDataException("Unarchive the project before changing asset tracking.");
        var observed = p.Assets.SingleOrDefault(a => string.Equals(a.Id, assetId, StringComparison.Ordinal))
            ?? throw new InvalidDataException("Select an exact existing asset identity.");
        if (observed.Required == required) throw new InvalidDataException("Required-file tracking already has this value.");
        var assets = p.Assets.Select(a => string.Equals(a.Id, observed.Id, StringComparison.Ordinal)
            ? new ProjectAssetReference(a.Id, a.Kind, a.RelativePath, required) : a);
        var replacement = new CadProject(p.Id, p.OwnerId, p.Name, p.DocumentPath, p.CreatedAt, Now(p), p.Category,
            p.Description, p.Tags, assets, p.ClientReference, p.Collection, p.Archived, p.CustomCategoryName);
        token.ThrowIfCancellationRequested();
        return Save(current, replacement);
    }

    /// <summary>Remove one exact observed asset ID from metadata only, even if its file is missing.
    /// Never deletes/moves/opens source bytes, the native document, snapshots or external copies.</summary>
    public static LocalProjectEntry Unlink(LocalProjectEntry entry, string owner, string assetId, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var current = Unchanged(entry, owner);
        var p = current.Project;
        if (p.Archived) throw new InvalidDataException("Unarchive the project before changing its asset links.");
        if (string.IsNullOrWhiteSpace(assetId) || !p.Assets.Any(a => string.Equals(a.Id, assetId, StringComparison.Ordinal)))
            throw new InvalidDataException("Select an exact existing asset identity; paths and invented IDs are not accepted.");
        var replacement = new CadProject(p.Id, p.OwnerId, p.Name, p.DocumentPath, p.CreatedAt, Now(p), p.Category,
            p.Description, p.Tags, p.Assets.Where(a => !string.Equals(a.Id, assetId, StringComparison.Ordinal)),
            p.ClientReference, p.Collection, p.Archived, p.CustomCategoryName);
        token.ThrowIfCancellationRequested();
        return Save(current, replacement);
    }

    public static LocalProjectEntry SaveConversation(LocalProjectEntry entry, string owner, byte[] transcript, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        _ = ConversationHistoryFile.Read(transcript); // exact export schema; no arbitrary provider/plan payload
        var current = Unchanged(entry, owner);
        if (current.Project.Archived || current.Project.Assets.Count >= CadProject.MaximumAssets) throw new InvalidDataException("Unarchive project/free an asset slot before saving a transcript.");
        var root = Path.GetDirectoryName(current.MetadataPath)!;
        var path = Path.Combine(root, "conversation-" + Guid.NewGuid().ToString("N") + ".json");
        token.ThrowIfCancellationRequested();
        // Never overwrite. A later metadata conflict can leave this explicit private transcript unassociated;
        // do not recursively delete or claim a multi-file transaction/secure erase.
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { output.Write(transcript); output.Flush(true); }
        return Associate(current, owner, path, ProjectAssetKind.Conversation);
    }

    public static LocalProjectEntry Unchanged(LocalProjectEntry entry, string owner)
    {
        var current = Read(entry.MetadataPath, owner);
        if (current.Project.Id != entry.Project.Id || current.Sha256 != entry.Sha256) throw new IOException("Stale project; reload before proceeding.");
        return current;
    }
    private static LocalProjectEntry Save(LocalProjectEntry entry, CadProject replacement)
    {
        ProjectMetadataFile.Update(entry.MetadataPath, entry.Sha256, replacement);
        return Read(entry.MetadataPath, replacement.OwnerId);
    }
    private static DateTimeOffset Now(CadProject p)
    {
        var now = DateTimeOffset.UtcNow; return now < p.ModifiedAt ? p.ModifiedAt : now;
    }
    private static string RequireDirectory(string path)
    {
        var info = new DirectoryInfo(Path.GetFullPath(path));
        if (!info.Exists) throw new DirectoryNotFoundException(info.FullName);
        for (DirectoryInfo? current = info; current is not null; current = current.Parent)
        {
            if (current.Name.StartsWith(".jj-stage-", StringComparison.OrdinalIgnoreCase)) throw new IOException("Quarantined staging directories are not projects.");
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked project directories refused.");
        }
        return info.FullName;
    }
}
