using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Projects;
using Xunit;

namespace JJ.JewelCad.Domain.Tests;

public sealed class ProjectDomainTests
{
    [Theory]
    [InlineData("../ring.3dm")]
    [InlineData("C:\\ring.3dm")]
    [InlineData("/ring.3dm")]
    [InlineData("assets//texture.png")]
    [InlineData("assets/CON.png")]
    [InlineData("assets/trailing./x.png")]
    public void RejectsUnsafePortablePaths(string path) =>
        Assert.Throws<DomainValidationException>(() => ProjectPaths.RequireRelativeFile(path));

    [Fact]
    public void NativeDocumentAndAssetPathsCannotCollide()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Throws<DomainValidationException>(() => new CadProject(Guid.NewGuid(), "owner", "Ring", "ring.3dm",
            now, now, JewelleryCategory.Rings, assets: new[]
            { new ProjectAssetReference("a", ProjectAssetKind.Other, "RING.3dm") }));
        Assert.Throws<DomainValidationException>(() => new CadProject(Guid.NewGuid(), "owner", "Ring", "ring.stl",
            now, now, JewelleryCategory.Rings));
    }

    [Fact]
    public void SearchScopesToOwnerAndMetadataWithoutInventingResults()
    {
        var now = DateTimeOffset.UtcNow;
        var own = new CadProject(Guid.NewGuid(), "a", "Engagement", "ring.3dm", now, now,
            JewelleryCategory.Rings, tags: new[] { "diamond" });
        var other = new CadProject(Guid.NewGuid(), "b", "Diamond", "ring.3dm", now, now, JewelleryCategory.Rings);
        Assert.Same(own, Assert.Single(new ProjectQuery("a") { Search = "diamond" }.Apply(new[] { own, other })));
        Assert.Empty(new ProjectQuery("a") { Search = "ruby" }.Apply(new[] { own, other }));
    }

    [Fact]
    public void HistoryDoesNotPromiseUndo()
    {
        var entry = new ProjectHistoryEntry(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow,
            ProjectOperationKind.Export, "Exported ring.3dm");
        Assert.False(entry.IsReversible);
    }
}
