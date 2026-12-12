using System.Threading;
using JJ.JewelCad.RhinoInside.Windows.Policy;
using NUnit.Framework;
using Rhino;
using Rhino.DocObjects;
using Rhino.FileIO;
using Rhino.Geometry;
using Rhino.Testing.Fixtures;

namespace JJ.JewelCad.RhinoChecks;

/// <summary>
/// Explicit synthetic fixtures, not inferred customer dimensions. Native geometry and file checks
/// do not certify the WPF host, plugin bridge, manufacturing readiness or customer document saves.
/// </summary>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
public sealed class NativeDocumentChecks : RhinoTestFixture
{
    [Test]
    public void LoadedRuntimeIsRhino8()
    {
        Assert.That(RhinoApp.Version.Major, Is.EqualTo(8), "Do not silently validate against a different Rhino major.");
    }

    [Test]
    public void SyntheticAnnulusBooleanHasExpectedVolume()
    {
        const double outerRadius = 10;
        const double innerRadius = 8;
        const double height = 3;
        const double tolerance = 0.001;
        using var outer = new Cylinder(new Circle(Plane.WorldXY, outerRadius), height).ToBrep(true, true);
        using var inner = new Cylinder(new Circle(Plane.WorldXY, innerRadius), height).ToBrep(true, true);
        var result = Brep.CreateBooleanDifference(outer, inner, tolerance);
        try
        {
            Assert.That(result, Has.Length.EqualTo(1), "Fixture must be one annular solid, not disconnected pieces.");
            Assert.That(result[0].IsValid && result[0].IsSolid, Is.True);
            using var mass = VolumeMassProperties.Compute(result[0]);
            Assert.That(mass, Is.Not.Null);
            var expected = Math.PI * (outerRadius * outerRadius - innerRadius * innerRadius) * height;
            Assert.That(mass.Volume, Is.EqualTo(expected).Within(0.001), "Synthetic analytic fixture volume mismatch.");
        }
        finally
        {
            if (result is not null)
                foreach (var brep in result) brep.Dispose();
        }
    }

    [Test]
    public void SyntheticClosedMeshHasExpectedVolume()
    {
        // Explicit synthetic millimetre box: no appearance-derived dimensions or customer data.
        using var mesh = Mesh.CreateFromBox(new BoundingBox(0, 0, 0, 4, 5, 6), 1, 1, 1);
        Assert.That(mesh, Is.Not.Null);
        Assert.That(mesh.IsValid && mesh.IsClosed, Is.True);
        using var mass = VolumeMassProperties.Compute(mesh);
        Assert.That(mass, Is.Not.Null);
        Assert.That(Math.Abs(mass.Volume), Is.EqualTo(120).Within(0.0001));
    }

    [Test]
    public void NativeWriteAndReadRetainIdentityLayerUnitsAndGeometry()
    {
        // Dedicated headless test document only: never adopt/replace the user's active document.
        using var document = RhinoDoc.CreateHeadless(null);
        document.ModelUnitSystem = UnitSystem.Millimeters;
        document.ModelAbsoluteTolerance = 0.001;
        using var layer = new Layer { Name = "JJ_SyntheticFixture" };
        var layerIndex = document.Layers.Add(layer);
        Assert.That(layerIndex, Is.GreaterThanOrEqualTo(0));
        var layerId = document.Layers[layerIndex].Id;
        using var geometry = new Box(new BoundingBox(0, 0, 0, 4, 5, 6)).ToBrep();
        using var attributes = new ObjectAttributes { LayerIndex = layerIndex, Name = "SyntheticBox" };
        attributes.SetUserString("jj.fixture", "synthetic-native-roundtrip");
        var objectId = document.Objects.AddBrep(geometry, attributes);
        Assert.That(objectId, Is.Not.EqualTo(Guid.Empty));
        var directory = Path.Combine(Path.GetTempPath(), "JJ-RhinoChecks-" + Guid.NewGuid().ToString("N"));
        var path = WorkspacePathPolicy.Validate(Path.Combine(directory, "fixture.3dm"));
        Directory.CreateDirectory(directory);
        try
        {
            using var options = new FileWriteOptions
            {
                WriteSelectedObjectsOnly = false,
                WriteGeometryOnly = false,
                WriteUserData = true,
                SuppressDialogBoxes = true
            };
            Assert.That(document.WriteFile(path, options), Is.True);
            Assert.That(File.Exists(path), Is.True);
            using var reopened = File3dm.Read(path);
            Assert.That(reopened, Is.Not.Null);
            Assert.That(reopened.Settings.ModelUnitSystem, Is.EqualTo(UnitSystem.Millimeters));
            Assert.That(reopened.Settings.ModelAbsoluteTolerance, Is.EqualTo(0.001));
            var saved = reopened.Objects.Single(item => item.Attributes.ObjectId == objectId);
            Assert.That(saved.Attributes.Name, Is.EqualTo("SyntheticBox"));
            Assert.That(saved.Attributes.GetUserString("jj.fixture"), Is.EqualTo("synthetic-native-roundtrip"));
            Assert.That(reopened.AllLayers.Any(item => item.Id == layerId && item.Name == "JJ_SyntheticFixture"), Is.True);
            Assert.That(saved.Attributes.LayerIndex, Is.EqualTo(layerIndex));
            Assert.That(saved.Geometry, Is.InstanceOf<Brep>());
            using var mass = VolumeMassProperties.Compute((Brep)saved.Geometry);
            Assert.That(mass.Volume, Is.EqualTo(120).Within(0.0001));
        }
        finally
        {
            // This GUID-named directory is created above and never contains customer files.
            Directory.Delete(directory, true);
        }
    }
}
