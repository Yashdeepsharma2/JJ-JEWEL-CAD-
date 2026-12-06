using JJ.JewelCad.Domain.Projects;
using JJ.JewelCad.Infrastructure.Files;
using Xunit;

namespace JJ.JewelCad.Infrastructure.Tests;

/// <summary>File-safety fixtures, not real Rhino documents and not geometry-preservation evidence.</summary>
public sealed class ProjectSnapshotStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jj-project-tests-" + Guid.NewGuid().ToString("N"));
    public ProjectSnapshotStoreTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private CadProject Source()
    {
        var path = Path.Combine(_root, "source");
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "ring.3dm"), "TEST BYTES ONLY: not a Rhino document");
        Directory.CreateDirectory(Path.Combine(path, "assets"));
        File.WriteAllText(Path.Combine(path, "assets", "material.json"), "{}");
        var now = DateTimeOffset.UtcNow;
        return new CadProject(Guid.NewGuid(), "owner", "Ring", "ring.3dm", now, now,
            JewelleryCategory.Rings, assets: new[]
            { new ProjectAssetReference("metal", ProjectAssetKind.Material, "assets/material.json") });
    }

    [Fact]
    public void MetadataRoundTripPreservesIdentityAndRefusesReplacement()
    {
        var project = Source();
        var path = Path.Combine(_root, "source", ProjectMetadataFile.FileName);
        ProjectMetadataFile.Create(path, project);
        var loaded = ProjectMetadataFile.Load(path);
        Assert.Equal(project.Id, loaded.Id);
        Assert.Equal(project.OwnerId, loaded.OwnerId);
        Assert.Equal(project.DocumentPath, loaded.DocumentPath);
        Assert.Equal("assets/material.json", Assert.Single(loaded.Assets).RelativePath);
        Assert.Throws<IOException>(() => ProjectMetadataFile.Create(path, project));
        Assert.Equal(project.Id, ProjectMetadataFile.Load(path).Id);
    }

    [Fact]
    public void SnapshotAndRestorePreserveBytesAndDoNotReplaceExistingDestination()
    {
        var project = Source();
        var store = new ProjectSnapshotStore();
        var snapshot = Path.Combine(_root, "v1");
        var manifest = store.Create(Path.Combine(_root, "source"), project, snapshot, "Before setting");
        Assert.Equal(3, manifest.Files.Length);
        var restored = Path.Combine(_root, "restored");
        store.RestoreCopy(snapshot, restored, project.Id);
        Assert.Equal(File.ReadAllBytes(Path.Combine(snapshot, "ring.3dm")),
            File.ReadAllBytes(Path.Combine(restored, "ring.3dm")));
        Assert.Throws<IOException>(() => store.RestoreCopy(snapshot, restored, project.Id));
    }

    [Fact]
    public void CorruptionRefusesRestoreAndLeavesCurrentSourceUntouched()
    {
        var project = Source();
        var store = new ProjectSnapshotStore();
        var snapshot = Path.Combine(_root, "v1");
        store.Create(Path.Combine(_root, "source"), project, snapshot, "Version");
        File.AppendAllText(Path.Combine(snapshot, "ring.3dm"), "corruption");
        var restored = Path.Combine(_root, "restored");
        Assert.Throws<InvalidDataException>(() => store.RestoreCopy(snapshot, restored, project.Id));
        Assert.False(Directory.Exists(restored));
        Assert.DoesNotContain("corruption", File.ReadAllText(Path.Combine(_root, "source", "ring.3dm")));
    }

    [Fact]
    public void MissingAssetDoesNotPublishPartialSnapshot()
    {
        var project = Source();
        File.Delete(Path.Combine(_root, "source", "assets", "material.json"));
        var target = Path.Combine(_root, "failed");
        Assert.Throws<FileNotFoundException>(() => new ProjectSnapshotStore().Create(
            Path.Combine(_root, "source"), project, target, "Version"));
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public void OtherProjectsSnapshotCannotBeRestoredAsThisProject()
    {
        var project = Source();
        var store = new ProjectSnapshotStore();
        var snapshot = Path.Combine(_root, "v1");
        store.Create(Path.Combine(_root, "source"), project, snapshot, "Version");
        Assert.Throws<InvalidDataException>(() => store.RestoreCopy(snapshot, Path.Combine(_root, "restored"), Guid.NewGuid()));
    }
}
