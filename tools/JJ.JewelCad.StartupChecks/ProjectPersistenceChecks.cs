using JJ.JewelCad.Domain.Projects;
using JJ.JewelCad.Infrastructure.Files;

internal static class ProjectPersistenceChecks
{
    public static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "jj-project-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var now = DateTimeOffset.UtcNow;
            var original = new CadProject(Guid.NewGuid(), "synthetic-owner", "Original", "model.3dm", now, now, JewelleryCategory.Custom, customCategoryName: "Fixture");
            var path = Path.Combine(root, ProjectMetadataFile.FileName);
            ProjectMetadataFile.Create(path, original);
            var first = ProjectMetadataFile.Fingerprint(path);
            var edit = new CadProject(original.Id, original.OwnerId, "Renamed", original.DocumentPath, now, now.AddSeconds(1), original.Category, archived: true, customCategoryName: "Fixture");
            ProjectMetadataFile.Update(path, first, edit);
            if (ProjectMetadataFile.Load(path).Name != "Renamed" || !ProjectMetadataFile.Load(path).Archived) throw new Exception("Project edit not persisted.");
            var second = ProjectMetadataFile.Fingerprint(path);
            MustFail(() => ProjectMetadataFile.Update(path, first, original));
            if (ProjectMetadataFile.Fingerprint(path) != second) throw new Exception("Stale edit modified project.");
            var wrong = new CadProject(Guid.NewGuid(), original.OwnerId, "Wrong", original.DocumentPath, now, now, original.Category, customCategoryName: "Fixture");
            MustFail(() => ProjectMetadataFile.Update(path, second, wrong));
            var bytes = File.ReadAllText(path);
            File.WriteAllText(path, bytes.Replace("\"Schema\": 1", "\"Schema\": 1, \"Schema\": 1", StringComparison.Ordinal));
            MustFail(() => ProjectMetadataFile.Load(path));
            File.WriteAllText(path, bytes.Replace("\"Schema\": 1", "\"Schema\": 1, \"unexpected\": true", StringComparison.Ordinal));
            MustFail(() => ProjectMetadataFile.Load(path));
            File.WriteAllText(path, bytes);
            // Opaque bytes only: deliberately NOT a fake native Rhino document/reopen fixture.
            File.WriteAllBytes(Path.Combine(root, "model.3dm"), new byte[] { 1, 2, 3 });
            var snapshot = Path.Combine(root, "snapshot");
            new ProjectSnapshotStore().Create(root, edit, snapshot, "Opaque byte fixture");
            var copy = Path.Combine(root, "copy");
            new ProjectSnapshotStore().RestoreCopy(snapshot, copy, edit.Id);
            if (!File.ReadAllBytes(Path.Combine(copy, "model.3dm")).SequenceEqual(new byte[] { 1, 2, 3 })) throw new Exception("Byte restore mismatch.");
            File.WriteAllBytes(Path.Combine(snapshot, "model.3dm"), new byte[] { 4 });
            MustFail(() => new ProjectSnapshotStore().Verify(snapshot));
        }
        finally { Directory.Delete(root, true); }
    }
    private static void MustFail(Action action)
    {
        try { action(); } catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException) { return; }
        throw new Exception("Unsafe project operation accepted.");
    }
}
