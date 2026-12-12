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
            // Metadata editing is source-linked to the Customer form; a future timestamp must not move backwards.
            var detailsFolder = Path.Combine(root, "details"); Directory.CreateDirectory(detailsFolder);
            var detailsPath = Path.Combine(detailsFolder, ProjectMetadataFile.FileName);
            var detailsProject = new CadProject(Guid.NewGuid(), original.OwnerId, "Before details", "not-opened.3dm", now,
                now.AddDays(2), JewelleryCategory.Rings, assets: new[] { new ProjectAssetReference("observed-reference", ProjectAssetKind.Other, "not-opened.bin") });
            ProjectMetadataFile.Create(detailsPath, detailsProject);
            var detailsEntry = ProjectWorkspaceStore.Read(detailsPath, original.OwnerId);
            LocalProjectEntry EditDetails(LocalProjectEntry observed, string owner, string name = "After details",
                JewelleryCategory category = JewelleryCategory.Custom, string custom = "Original custom category",
                string[]? tags = null, CancellationToken token = default) =>
                ProjectWorkspaceStore.EditDetails(observed, owner, name, category, custom, "Private description",
                    tags ?? new[] { "handmade", "HANDMADE", "comma, stays" }, "Private client", "Collection A", true, token);
            MustFail(() => EditDetails(detailsEntry, "wrong-machine"));
            MustFail(() => EditDetails(detailsEntry, original.OwnerId, name: ""));
            MustFail(() => EditDetails(detailsEntry, original.OwnerId, category: (JewelleryCategory)999));
            MustFail(() => EditDetails(detailsEntry, original.OwnerId, custom: ""));
            MustFail(() => EditDetails(detailsEntry, original.OwnerId, tags: Enumerable.Range(0, 65).Select(n => "tag" + n).ToArray()));
            MustFail(() => EditDetails(detailsEntry, original.OwnerId, tags: new[] { new string('x', 65) }));
            using (var canceledDetails = new CancellationTokenSource())
            {
                canceledDetails.Cancel();
                try { EditDetails(detailsEntry, original.OwnerId, token: canceledDetails.Token); throw new Exception("Canceled details edit committed."); }
                catch (OperationCanceledException) { }
            }
            if (ProjectMetadataFile.Fingerprint(detailsPath) != detailsEntry.Sha256) throw new Exception("Refused details edit changed metadata.");
            var details = EditDetails(detailsEntry, original.OwnerId);
            var d = details.Project;
            if (d.Id != detailsProject.Id || d.OwnerId != original.OwnerId || d.CreatedAt != detailsProject.CreatedAt ||
                d.ModifiedAt < detailsProject.ModifiedAt || d.DocumentPath != detailsProject.DocumentPath ||
                d.Assets.Count != 1 || d.Assets[0].Id != "observed-reference" || d.Assets[0].RelativePath != "not-opened.bin" || !d.Assets[0].Required ||
                d.Name != "After details" || d.Category != JewelleryCategory.Custom || d.CustomCategoryName != "Original custom category" ||
                d.Description != "Private description" || d.ClientReference != "Private client" || d.Collection != "Collection A" || !d.Archived ||
                !d.Tags.SequenceEqual(new[] { "handmade", "comma, stays" })) throw new Exception("Details edit lost requested/preserved fields.");
            MustFail(() => ProjectWorkspaceStore.Unchanged(detailsEntry, original.OwnerId)); // Directory selection must reject changed observations.
            MustFail(() => EditDetails(detailsEntry, original.OwnerId));
            var detailsQuery = new ProjectQuery(original.OwnerId) { IncludeArchived = true, Search = "Private client", Tag = "HANDMADE", Category = JewelleryCategory.Custom };
            var detailsScan = ProjectWorkspaceStore.Scan(detailsFolder, detailsQuery);
            if (detailsScan.Entries.Length != 1 || detailsScan.Entries[0].Sha256 != details.Sha256) throw new Exception("Edited details not searchable by client/category/tag.");
            if (ProjectWorkspaceStore.Scan(detailsFolder, new ProjectQuery(original.OwnerId)).Entries.Length != 0) throw new Exception("Archived details escaped default filtering.");
            var unarchived = ProjectWorkspaceStore.EditDetails(details, original.OwnerId, d.Name, d.Category, d.CustomCategoryName,
                d.Description, d.Tags, d.ClientReference, d.Collection, false);
            if (unarchived.Project.Archived || ProjectWorkspaceStore.Scan(detailsFolder, new ProjectQuery(original.OwnerId)).Entries.Length != 1)
                throw new Exception("Explicit unarchive did not restore search visibility.");
            // CAS intentionally retains its cooperating-writer lock file; it is not a native/reference asset.
            var expectedMetadataFiles = new[] { detailsPath, detailsPath + ".jjlock" }.OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (!Directory.EnumerateFiles(detailsFolder).OrderBy(p => p, StringComparer.Ordinal).SequenceEqual(expectedMetadataFiles) ||
                new FileInfo(detailsPath + ".jjlock").Length != 0)
                throw new Exception("Metadata edit created unexpected files or wrote private data into its lock.");
            // Real temporary opaque files: asset relink preserves identity/bytes, not CAD/content validity.
            var assetFolder = Path.Combine(root, "asset-relink"); Directory.CreateDirectory(assetFolder);
            var assetPath = Path.Combine(assetFolder, ProjectMetadataFile.FileName);
            var beforeFile = Path.Combine(assetFolder, "before.bin"); var afterFile = Path.Combine(assetFolder, "after.bin");
            var siblingFile = Path.Combine(assetFolder, "sibling.bin"); var nativeFile = Path.Combine(assetFolder, "native.3dm");
            File.WriteAllBytes(beforeFile, new byte[] { 7, 8 }); File.WriteAllBytes(afterFile, new byte[] { 9, 10 });
            File.WriteAllBytes(siblingFile, new byte[] { 11 }); File.WriteAllBytes(nativeFile, new byte[] { 12 });
            var assetProject = new CadProject(Guid.NewGuid(), original.OwnerId, "Asset fixture", "native.3dm", now,
                now.AddDays(2), JewelleryCategory.Custom, "Description", new[] { "tag" }, new[] {
                    new ProjectAssetReference("exact-target", ProjectAssetKind.ReferenceDocument, "before.bin", false),
                    new ProjectAssetReference("sibling-target", ProjectAssetKind.Other, "sibling.bin", true) }, "Client", "Collection", false, "Fixture");
            ProjectMetadataFile.Create(assetPath, assetProject);
            var assetEntry = ProjectWorkspaceStore.Read(assetPath, original.OwnerId);
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, "wrong-machine", "exact-target", afterFile));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "invented", afterFile));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "EXACT-TARGET", afterFile));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "before.bin", afterFile));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", beforeFile));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", siblingFile));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", nativeFile));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", assetPath));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", Path.Combine(root, "conversation.json")));
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", Path.Combine(assetFolder, "missing.bin")));
            var internalFile = Path.Combine(assetFolder, ".jj-edit-fixture"); File.WriteAllText(internalFile, "fixture");
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", internalFile));
            var lockAssetFile = Path.Combine(assetFolder, "internal.jjlock"); File.WriteAllText(lockAssetFile, "fixture");
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", lockAssetFile));
            using (var canceledRelink = new CancellationTokenSource())
            {
                canceledRelink.Cancel();
                try { ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", afterFile, canceledRelink.Token); throw new Exception("Canceled asset relink committed."); }
                catch (OperationCanceledException) { }
            }
            if (ProjectMetadataFile.Fingerprint(assetPath) != assetEntry.Sha256) throw new Exception("Refused relink modified metadata.");
            var assetRelinked = ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", afterFile);
            var r = assetRelinked.Project;
            if (r.Id != assetProject.Id || r.OwnerId != assetProject.OwnerId || r.CreatedAt != assetProject.CreatedAt ||
                r.ModifiedAt < assetProject.ModifiedAt || r.Name != assetProject.Name || r.DocumentPath != assetProject.DocumentPath ||
                r.Category != assetProject.Category || r.CustomCategoryName != assetProject.CustomCategoryName || r.Description != assetProject.Description ||
                r.ClientReference != assetProject.ClientReference || r.Collection != assetProject.Collection || r.Archived != assetProject.Archived ||
                !r.Tags.SequenceEqual(assetProject.Tags) || r.Assets.Count != 2 || r.Assets[0].Id != "exact-target" ||
                r.Assets[0].Kind != ProjectAssetKind.ReferenceDocument || r.Assets[0].Required || r.Assets[0].RelativePath != "after.bin" ||
                r.Assets[1].Id != "sibling-target" || r.Assets[1].RelativePath != "sibling.bin" || r.Assets[1].Kind != ProjectAssetKind.Other || !r.Assets[1].Required)
                throw new Exception("Asset relink changed unrelated metadata/identity/required state/order.");
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(assetEntry, original.OwnerId, "exact-target", beforeFile));
            // Missing old source is repairable without recreating/deleting that source.
            var heldAfter = afterFile + ".held"; File.Move(afterFile, heldAfter);
            var repaired = ProjectWorkspaceStore.RelinkAsset(assetRelinked, original.OwnerId, "exact-target", beforeFile);
            if (repaired.Project.Assets[0].RelativePath != "before.bin" || File.Exists(afterFile)) throw new Exception("Missing-old-file relink fabricated source bytes.");
            MustFail(() => ProjectWorkspaceStore.SetAssetRequired(repaired, "wrong-machine", "exact-target", true));
            MustFail(() => ProjectWorkspaceStore.SetAssetRequired(repaired, original.OwnerId, "EXACT-TARGET", true));
            MustFail(() => ProjectWorkspaceStore.SetAssetRequired(repaired, original.OwnerId, "invented", true));
            MustFail(() => ProjectWorkspaceStore.SetAssetRequired(repaired, original.OwnerId, "exact-target", false));
            using (var canceledRequired = new CancellationTokenSource())
            {
                canceledRequired.Cancel();
                try { ProjectWorkspaceStore.SetAssetRequired(repaired, original.OwnerId, "exact-target", true, canceledRequired.Token); throw new Exception("Canceled required change committed."); }
                catch (OperationCanceledException) { }
            }
            if (ProjectMetadataFile.Fingerprint(assetPath) != repaired.Sha256) throw new Exception("Rejected tracking edit changed metadata.");
            // Missing files may explicitly become required; the metadata operation must not fabricate them.
            File.Move(beforeFile, beforeFile + ".held");
            var requiredAsset = ProjectWorkspaceStore.SetAssetRequired(repaired, original.OwnerId, "exact-target", true);
            if (!requiredAsset.Project.Assets[0].Required || File.Exists(beforeFile) ||
                requiredAsset.Project.Assets[0].Id != "exact-target" || requiredAsset.Project.Assets[0].RelativePath != "before.bin" ||
                requiredAsset.Project.Assets[0].Kind != ProjectAssetKind.ReferenceDocument ||
                requiredAsset.Project.Assets[1].Id != "sibling-target" || !requiredAsset.Project.Assets[1].Required ||
                requiredAsset.Project.DocumentPath != repaired.Project.DocumentPath || requiredAsset.Project.Id != repaired.Project.Id ||
                requiredAsset.Project.OwnerId != repaired.Project.OwnerId || requiredAsset.Project.CreatedAt != repaired.Project.CreatedAt ||
                requiredAsset.Project.ModifiedAt < repaired.Project.ModifiedAt || requiredAsset.Project.Name != repaired.Project.Name ||
                requiredAsset.Project.Category != repaired.Project.Category || requiredAsset.Project.CustomCategoryName != repaired.Project.CustomCategoryName ||
                requiredAsset.Project.Description != repaired.Project.Description || requiredAsset.Project.Collection != repaired.Project.Collection ||
                requiredAsset.Project.ClientReference != repaired.Project.ClientReference || !requiredAsset.Project.Tags.SequenceEqual(repaired.Project.Tags))
                throw new Exception("Required tracking edit changed unrelated fields or source bytes.");
            var previousTracking = repaired;
            MustFail(() => ProjectWorkspaceStore.SetAssetRequired(previousTracking, original.OwnerId, "exact-target", true));
            repaired = ProjectWorkspaceStore.SetAssetRequired(requiredAsset, original.OwnerId, "exact-target", false);
            if (repaired.Project.Assets[0].Required) throw new Exception("Explicit optional tracking was not saved.");
            File.Move(beforeFile + ".held", beforeFile);
            var archivedAsset = ProjectWorkspaceStore.EditDetails(repaired, original.OwnerId, r.Name, r.Category, r.CustomCategoryName,
                r.Description, r.Tags, r.ClientReference, r.Collection, true);
            MustFail(() => ProjectWorkspaceStore.RelinkAsset(archivedAsset, original.OwnerId, "exact-target", heldAfter));
            MustFail(() => ProjectWorkspaceStore.SetAssetRequired(archivedAsset, original.OwnerId, "exact-target", true));
            if (!File.ReadAllBytes(beforeFile).SequenceEqual(new byte[] { 7, 8 }) || !File.ReadAllBytes(heldAfter).SequenceEqual(new byte[] { 9, 10 }) ||
                !File.ReadAllBytes(siblingFile).SequenceEqual(new byte[] { 11 }) || !File.ReadAllBytes(nativeFile).SequenceEqual(new byte[] { 12 }))
                throw new Exception("Metadata-only relink modified original/replacement/sibling/native bytes.");
            var reviewFolder = Path.Combine(root, "link-review"); Directory.CreateDirectory(reviewFolder);
            Directory.CreateDirectory(Path.Combine(reviewFolder, "is-directory.bin"));
            var reviewData = Path.Combine(reviewFolder, "available.bin"); File.WriteAllBytes(reviewData, new byte[] { 21, 22 });
            var reviewPath = Path.Combine(reviewFolder, ProjectMetadataFile.FileName);
            ProjectMetadataFile.Create(reviewPath, new CadProject(Guid.NewGuid(), original.OwnerId, "Review fixture", "missing-native.3dm",
                now, now, JewelleryCategory.Rings, assets: new[] {
                    new ProjectAssetReference("present", ProjectAssetKind.Other, "available.bin"),
                    new ProjectAssetReference("optional", ProjectAssetKind.Other, "missing.bin", false),
                    new ProjectAssetReference("refused", ProjectAssetKind.Other, "is-directory.bin") }));
            var reviewEntry = ProjectWorkspaceStore.Read(reviewPath, original.OwnerId);
            var linkReview = ProjectWorkspaceStore.ReviewLinks(reviewEntry, original.OwnerId);
            if (linkReview.Links.Length != 4 || linkReview.MissingRequired != 1 || linkReview.Refused != 1 ||
                linkReview.Links[0].State != ProjectLinkState.Missing || !linkReview.Links[0].Required ||
                linkReview.Links[1].Id != "present" || linkReview.Links[1].State != ProjectLinkState.Available ||
                linkReview.Links[2].State != ProjectLinkState.Missing || linkReview.Links[2].Required ||
                linkReview.Links[3].State != ProjectLinkState.Refused)
                throw new Exception("Link review conflated missing/optional/refused/available paths.");
            MustFail(() => ProjectWorkspaceStore.ReviewLinks(reviewEntry, "wrong-machine"));
            using (var canceledReview = new CancellationTokenSource())
            {
                canceledReview.Cancel();
                try { ProjectWorkspaceStore.ReviewLinks(reviewEntry, original.OwnerId, canceledReview.Token); throw new Exception("Canceled review returned success."); }
                catch (OperationCanceledException) { }
            }
            if (ProjectMetadataFile.Fingerprint(reviewPath) != reviewEntry.Sha256 ||
                !File.ReadAllBytes(reviewData).SequenceEqual(new byte[] { 21, 22 }) || File.Exists(Path.Combine(reviewFolder, "missing.bin")))
                throw new Exception("Read-only link review wrote metadata/source bytes.");
            var reviewedProject = reviewEntry.Project;
            var archivedReview = ProjectWorkspaceStore.EditDetails(reviewEntry, original.OwnerId, reviewedProject.Name, reviewedProject.Category,
                reviewedProject.CustomCategoryName, reviewedProject.Description, reviewedProject.Tags, reviewedProject.ClientReference, reviewedProject.Collection, true);
            MustFail(() => ProjectWorkspaceStore.ReviewLinks(reviewEntry, original.OwnerId));
            if (ProjectWorkspaceStore.ReviewLinks(archivedReview, original.OwnerId).Links.Length != 4)
                throw new Exception("Read-only archived link review was disabled.");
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
