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
            // Pure file fixtures: linked conversation/plan bytes are never executed, inferred or approved.
            var entry = ProjectWorkspaceStore.Read(path, original.OwnerId);
            File.WriteAllText(Path.Combine(root, "conversation.json"), "{\"syntheticFixture\":true}");
            var associated = ProjectWorkspaceStore.Associate(entry, original.OwnerId, Path.Combine(root, "conversation.json"), ProjectAssetKind.Conversation);
            if (associated.Project.Assets.Count != 1 || associated.Project.Assets[0].Kind != ProjectAssetKind.Conversation) throw new Exception("Project association not persisted.");
            MustFail(() => ProjectWorkspaceStore.Associate(entry, original.OwnerId, Path.Combine(root, "conversation.json"), ProjectAssetKind.Conversation));
            MustFail(() => ProjectWorkspaceStore.Read(path, "other-owner"));
            MustFail(() => ProjectWorkspaceStore.RelativeExistingFile(root, Path.Combine(root, "..", "outside.json")));
            File.WriteAllBytes(Path.Combine(root, "moved.3dm"), new byte[] { 1, 2, 3 });
            var relinked = ProjectWorkspaceStore.RelinkDocument(associated, original.OwnerId, Path.Combine(root, "moved.3dm"));
            if (relinked.Project.DocumentPath != "moved.3dm" || relinked.Project.Id != original.Id) throw new Exception("Relink rebound identity.");
            var independent = Path.Combine(root, "independent");
            var manifest = new ProjectSnapshotStore().Duplicate(relinked, original.OwnerId, independent, "Independent fixture");
            var copied = ProjectWorkspaceStore.Read(Path.Combine(independent, ProjectMetadataFile.FileName), original.OwnerId);
            if (manifest.ProjectId == original.Id || copied.Project.Id != manifest.ProjectId || copied.Project.Archived || copied.Project.Assets.Count != 1) throw new Exception("Independent copy identity/assets invalid.");
            if (ProjectMetadataFile.Fingerprint(path) != relinked.Sha256) throw new Exception("Duplication modified original metadata.");
            var quarantined = Path.Combine(root, ".jj-stage-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(quarantined);
            File.Copy(copied.MetadataPath, Path.Combine(quarantined, ProjectMetadataFile.FileName));
            MustFail(() => ProjectWorkspaceStore.Read(Path.Combine(quarantined, ProjectMetadataFile.FileName), original.OwnerId));
            var scan = ProjectWorkspaceStore.Scan(root, new ProjectQuery(original.OwnerId) { Search = "Independent" });
            if (scan.Entries.Length != 1 || scan.Entries[0].Project.Id != copied.Project.Id || scan.Refused == 0) throw new Exception("Owner-filtered search/duplicate-ID exclusion failed.");
            if (File.Exists(Path.Combine(independent, ProjectSnapshotStore.ManifestName))) throw new Exception("Editable duplicate falsely retained immutable snapshot manifest.");
            var transcript = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, messages = new[] { new { Role = "User", Text = "Synthetic private transcript fixture", IsUser = true, CreatedAt = now } } });
            var saved = ProjectWorkspaceStore.SaveConversation(copied, original.OwnerId, transcript);
            var transcriptLink = saved.Project.Assets.Last();
            var history = ConversationHistoryFile.Read(File.ReadAllBytes(Path.Combine(independent, transcriptLink.RelativePath)));
            if (transcriptLink.Kind != ProjectAssetKind.Conversation || history.Messages.Count != 1 || history.Messages[0].Text != "Synthetic private transcript fixture") throw new Exception("Project transcript persistence failed.");
            var retainedLink = saved.Project.Assets.First();
            var retainedFile = Path.Combine(independent, retainedLink.RelativePath);
            var retainedBytes = File.ReadAllBytes(retainedFile);
            var transcriptFile = Path.Combine(independent, transcriptLink.RelativePath);
            var transcriptBytes = File.ReadAllBytes(transcriptFile);
            MustFail(() => ProjectWorkspaceStore.Unlink(saved, "other-owner", retainedLink.Id));
            MustFail(() => ProjectWorkspaceStore.Unlink(saved, original.OwnerId, "invented-asset-id"));
            MustFail(() => ProjectWorkspaceStore.Unlink(saved, original.OwnerId, retainedLink.RelativePath));
            using (var canceledUnlink = new CancellationTokenSource())
            {
                canceledUnlink.Cancel();
                try { ProjectWorkspaceStore.Unlink(saved, original.OwnerId, retainedLink.Id, canceledUnlink.Token); throw new Exception("Canceled unlink committed."); }
                catch (OperationCanceledException) { }
            }
            if (ProjectMetadataFile.Fingerprint(saved.MetadataPath) != saved.Sha256) throw new Exception("Refused unlink changed metadata.");
            var unlinked = ProjectWorkspaceStore.Unlink(saved, original.OwnerId, retainedLink.Id);
            if (unlinked.Project.Id != saved.Project.Id || unlinked.Project.OwnerId != saved.Project.OwnerId ||
                unlinked.Project.CreatedAt != saved.Project.CreatedAt || unlinked.Project.DocumentPath != saved.Project.DocumentPath ||
                unlinked.Project.Name != saved.Project.Name || unlinked.Project.Archived != saved.Project.Archived ||
                unlinked.Project.Description != saved.Project.Description || unlinked.Project.Category != saved.Project.Category ||
                unlinked.Project.CustomCategoryName != saved.Project.CustomCategoryName || unlinked.Project.ClientReference != saved.Project.ClientReference ||
                unlinked.Project.Collection != saved.Project.Collection || !unlinked.Project.Tags.SequenceEqual(saved.Project.Tags) ||
                unlinked.Project.Assets.Count != 1 || unlinked.Project.Assets[0].Id != transcriptLink.Id || !unlinked.Project.Assets[0].Required)
                throw new Exception("Unlink modified unrelated project fields/links.");
            if (!File.ReadAllBytes(retainedFile).SequenceEqual(retainedBytes) || !File.ReadAllBytes(transcriptFile).SequenceEqual(transcriptBytes)) throw new Exception("Metadata unlink changed private source bytes.");
            MustFail(() => ProjectWorkspaceStore.Unlink(saved, original.OwnerId, transcriptLink.Id)); // stale observation
            MustFail(() => ProjectWorkspaceStore.Unlink(relinked, original.OwnerId, associated.Project.Assets[0].Id)); // archived original
            var held = transcriptFile + ".held";
            File.Move(transcriptFile, held); // Explicitly missing required fixture; never a customer file.
            var missingUnlinked = ProjectWorkspaceStore.Unlink(unlinked, original.OwnerId, transcriptLink.Id);
            if (missingUnlinked.Project.Assets.Count != 0 || !File.ReadAllBytes(held).SequenceEqual(transcriptBytes)) throw new Exception("Missing-link repair touched source/sibling bytes.");
            File.Move(held, transcriptFile);
            if (ProjectMetadataFile.Fingerprint(path) != relinked.Sha256) throw new Exception("Independent unlink changed original project metadata.");
            MustFail(() => ProjectWorkspaceStore.SaveConversation(relinked, original.OwnerId, transcript)); // archived project
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            try { new ProjectSnapshotStore().Duplicate(relinked, original.OwnerId, Path.Combine(root, "cancelled"), "Cancelled fixture", cancel.Token); throw new Exception("Cancelled copy accepted."); }
            catch (OperationCanceledException) { }
            if (Directory.Exists(Path.Combine(root, "cancelled"))) throw new Exception("Cancelled copy was published.");
            File.WriteAllBytes(Path.Combine(snapshot, "model.3dm"), new byte[] { 4 });
            MustFail(() => new ProjectSnapshotStore().Verify(snapshot));
        }
        finally { Directory.Delete(root, true); }
    }
    private static void MustFail(Action action)
    {
        try { action(); } catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException or JJ.JewelCad.Domain.DomainValidationException) { return; }
        throw new Exception("Unsafe project operation accepted.");
    }
}
