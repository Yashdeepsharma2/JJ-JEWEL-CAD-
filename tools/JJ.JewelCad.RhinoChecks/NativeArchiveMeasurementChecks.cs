using System.Threading;
using JJ.JewelCad.RhinoPlugin;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Rhino;
using Rhino.FileIO;
using Rhino.Geometry;
using Rhino.Testing.Fixtures;

namespace JJ.JewelCad.RhinoChecks;

[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
public sealed class NativeArchiveMeasurementChecks : RhinoTestFixture
{
    [TestCase(UnitSystem.Millimeters, 1.0)]
    [TestCase(UnitSystem.Centimeters, 10.0)]
    [TestCase(UnitSystem.Meters, 1000.0)]
    [TestCase(UnitSystem.Inches, 25.4)]
    [TestCase(UnitSystem.Feet, 304.8)]
    public void ArchiveBoundsUseActualStoredUnits(UnitSystem units, double scale)
    {
        using var doc = RhinoDoc.CreateHeadless(null);
        doc.ModelUnitSystem = units;
        using var box = new Box(new BoundingBox(0, 0, 0, 2, 3, 4)).ToBrep();
        Assert.That(doc.Objects.AddBrep(box), Is.Not.EqualTo(Guid.Empty));
        WithArchive(doc, path =>
        {
            var original = File.ReadAllBytes(path);
            var result = new RhinoExportService(NullLogger<RhinoExportService>.Instance).ReopenThreeDm(path);
            Assert.That(result.Error, Is.Null);
            Assert.That(result.ObjectCount, Is.EqualTo(1));
            Assert.That(result.SizeXmm, Is.EqualTo(2 * scale).Within(1e-8));
            Assert.That(result.SizeYmm, Is.EqualTo(3 * scale).Within(1e-8));
            Assert.That(result.SizeZmm, Is.EqualTo(4 * scale).Within(1e-8));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        });
    }

    [Test]
    public void UnitlessArchiveDoesNotClaimMillimetreDimensions()
    {
        using var doc = RhinoDoc.CreateHeadless(null);
        doc.ModelUnitSystem = UnitSystem.None;
        doc.Objects.AddPoint(new Point3d(1, 2, 3));
        WithArchive(doc, path =>
        {
            var result = new RhinoExportService(NullLogger<RhinoExportService>.Instance).ReopenThreeDm(path);
            Assert.That(result.Error, Is.Not.Null);
            Assert.That(result.SizeXmm, Is.Zero);
        });
    }

    [Test]
    public void EmptyArchiveAndOtherExtensionsAreNotVerified()
    {
        var service = new RhinoExportService(NullLogger<RhinoExportService>.Instance);
        Assert.That(service.ReopenThreeDm("not-an-archive.stl").Error, Is.Not.Null);
        using var doc = RhinoDoc.CreateHeadless(null);
        WithArchive(doc, path => Assert.That(service.ReopenThreeDm(path).Error, Is.Not.Null));
    }

    private static void WithArchive(RhinoDoc document, Action<string> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), "JJ-ArchiveUnits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "synthetic.3dm");
            using var options = new FileWriteOptions { SuppressDialogBoxes = true };
            Assert.That(document.WriteFile(path, options), Is.True);
            action(path);
        }
        finally { Directory.Delete(directory, true); }
    }
}
