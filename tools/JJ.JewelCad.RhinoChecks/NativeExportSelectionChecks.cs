using System.Threading;
using JJ.JewelCad.Domain.Export;
using JJ.JewelCad.RhinoPlugin;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Rhino;
using Rhino.Geometry;
using Rhino.Testing.Fixtures;

namespace JJ.JewelCad.RhinoChecks;

/// <summary>Links actual production export service; licensed Rhino required, not local/static evidence.</summary>
[TestFixture]
[NonParallelizable]
[Apartment(ApartmentState.STA)]
public sealed class NativeExportSelectionChecks : RhinoTestFixture
{
    private static ExportRequest Request(params Guid[] ids) => new(
        Guid.NewGuid().ToString("N"), "synthetic-export-check", ExportFormats.ById(ExportFormats.ThreeDmId)!,
        ExportScope.Assembly, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".3dm"),
        ids.Select(id => id.ToString()));

    [Test]
    public void OriginallyEmptySelectionIsRestoredToEmpty()
    {
        using var doc = RhinoDoc.CreateHeadless(null);
        var id = doc.Objects.AddPoint(new Point3d(1, 2, 3));
        var service = new RhinoExportService(NullLogger<RhinoExportService>.Instance);
        try
        {
            Assert.That(service.SelectObjectsFor(doc, Request(id), out var previous), Is.Empty);
            Assert.That(previous, Is.Empty);
            Assert.That(doc.Objects.GetSelectedObjects(false, false).Select(item => item.Id), Is.EquivalentTo(new[] { id }));
            service.RestoreSelection(doc, previous);
            Assert.That(doc.Objects.GetSelectedObjects(false, false), Is.Empty);
        }
        finally { doc.Objects.UnselectAll(); }
    }

    [Test]
    public void MissingTargetRefusesBeforeChangingExistingSelection()
    {
        using var doc = RhinoDoc.CreateHeadless(null);
        var original = doc.Objects.AddPoint(new Point3d(1, 0, 0));
        var target = doc.Objects.AddPoint(new Point3d(2, 0, 0));
        doc.Objects.Select(original);
        var service = new RhinoExportService(NullLogger<RhinoExportService>.Instance);
        var missing = service.SelectObjectsFor(doc, Request(target, Guid.NewGuid()), out var previous);
        Assert.That(missing, Has.Count.EqualTo(1));
        Assert.That(previous, Is.EquivalentTo(new[] { original }));
        Assert.That(doc.Objects.GetSelectedObjects(false, false).Select(item => item.Id), Is.EquivalentTo(previous));
    }

    [Test]
    public void LockedTargetIsNotSilentlyOmitted()
    {
        using var doc = RhinoDoc.CreateHeadless(null);
        var id = doc.Objects.AddPoint(new Point3d(1, 2, 3));
        Assert.That(doc.Objects.Lock(id, true), Is.True);
        var service = new RhinoExportService(NullLogger<RhinoExportService>.Instance);
        Assert.That(service.SelectObjectsFor(doc, Request(id), out _), Has.Count.EqualTo(1));
        Assert.That(doc.Objects.GetSelectedObjects(false, false), Is.Empty);
    }
}
