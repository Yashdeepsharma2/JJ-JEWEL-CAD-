using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Text;
using Xunit;
namespace JJ.JewelCad.Domain.Tests;
public sealed class CylindricalLetterPlacementTests
{
    private static LetterSolid Sample() => new("test", 65, new SettingMesh(new[] {
        new SettingMesh.Vertex(0, 0, -0.3), new SettingMesh.Vertex(1, 0, -0.3),
        new SettingMesh.Vertex(0, 2, -0.3), new SettingMesh.Vertex(0, 0, 0) }, new[] {0,2,1,0,1,3,1,2,3,2,0,3}));
    [Fact] public void CylinderPreservesAxialHeightAndRadialRelief()
    {
        var wrapped = TextPlacementEngine.WrapOntoCylinder(Sample(), 10, 0, 5, 0);
        var a = wrapped.Mesh.Vertices[0]; var top = wrapped.Mesh.Vertices[2]; var outer = wrapped.Mesh.Vertices[3];
        Assert.Equal(9.7, Math.Sqrt(a.X*a.X + a.Y*a.Y), 8);
        Assert.Equal(10, Math.Sqrt(outer.X*outer.X + outer.Y*outer.Y), 8);
        Assert.Equal(5, a.Z, 8); Assert.Equal(7, top.Z, 8);
        Assert.True(wrapped.Mesh.IsClosedManifold());
        Assert.True(wrapped.Mesh.VolumeCubicMillimeters() > 0);
    }
    [Fact] public void ReliefCannotCrossAxis() => Assert.Throws<DomainValidationException>(() =>
        TextPlacementEngine.WrapOntoCylinder(new LetterSolid("test",65, Sample().Mesh.Translate(0,0,-12)), 10, 0, 0, 0));
}
