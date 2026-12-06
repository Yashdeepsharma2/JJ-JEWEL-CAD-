using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Swaps equal-cardinality staged component output without deleting ANY original object ID.
/// Topology/cardinality changes fail closed; partial swaps restore geometry AND attributes before returning failure.</summary>
internal static class NativeComponentReplacement
{
    internal static bool TrySwap(RhinoDoc document, RhinoObject[] originals, List<Guid> stagedIds, out bool uncertain)
    {
        uncertain = false;
        if (originals.Length != stagedIds.Count || originals.Length == 0 || originals.Any(o => o.IsLocked || o.IsHidden || o.IsReference)) return false;
        // Explicit persisted indices define logical membership, never enumeration order.
        if (!TryOrder(originals, out originals)) return false;
        var staged = stagedIds.Select(id => document.Objects.FindId(id)).ToArray();
        if (staged.Any(o => o is null || o.Geometry is not Brep { IsValid: true, IsSolid: true })) return false;
        if (!TryOrder(staged.Select(o => o!).ToArray(), out var orderedStaged)) return false;
        staged = orderedStaged;
        for (var i = 0; i < originals.Length; i++)
            if (!string.Equals(originals[i].Attributes.GetUserString("JJ.JewelCad.PartLabel"), staged[i]!.Attributes.GetUserString("JJ.JewelCad.PartLabel"), StringComparison.Ordinal)) return false;
        var backups = new List<(Guid Id, GeometryBase Geometry, ObjectAttributes Attributes)>();
        var changed = new List<Guid>();
        try
        {
            foreach (var original in originals) backups.Add((original.Id, original.Geometry.Duplicate(), original.Attributes.Duplicate()));
            for (var i = 0; i < originals.Length; i++)
            {
                var id = originals[i].Id; var source = staged[i]!;
                using var attributes = backups[i].Attributes.Duplicate();
                // Keep layer/material/colour and unrelated user metadata. Replace managed generator provenance only.
                foreach (var key in source.Attributes.GetUserStrings().AllKeys)
                    if (key is not null && key.StartsWith("JJ.JewelCad.", StringComparison.Ordinal)) attributes.SetUserString(key, source.Attributes.GetUserString(key));
                attributes.Name = source.Attributes.Name;
                changed.Add(id);
                if (!document.Objects.Replace(id, source.Geometry, false) || !document.Objects.ModifyAttributes(id, attributes, true) ||
                    document.Objects.FindId(id) is not { } current || !GeometryBase.GeometryEquals(current.Geometry, source.Geometry))
                    throw new InvalidOperationException("Stable-ID component replacement refused.");
            }
            foreach (var stagedId in stagedIds)
                if (!document.Objects.Delete(stagedId, true)) throw new InvalidOperationException("Staged cleanup refused.");
            stagedIds.Clear(); stagedIds.AddRange(originals.Select(o => o.Id));
            return true;
        }
        catch
        {
            foreach (var id in changed.AsEnumerable().Reverse())
            {
                var backup = backups.Single(b => b.Id == id);
                try
                {
                    if (!document.Objects.Replace(id, backup.Geometry, false) || !document.Objects.ModifyAttributes(id, backup.Attributes, true) ||
                        document.Objects.FindId(id) is not { } restored || !GeometryBase.GeometryEquals(restored.Geometry, backup.Geometry)) uncertain = true;
                }
                catch { uncertain = true; }
            }
            return false;
        }
        finally { foreach (var b in backups) { b.Geometry.Dispose(); b.Attributes.Dispose(); } }
    }
    private static bool TryOrder(RhinoObject[] objects, out RhinoObject[] ordered)
    {
        ordered = Array.Empty<RhinoObject>();
        var indexed = new Dictionary<int, RhinoObject>();
        foreach (var item in objects)
        {
            if (!int.TryParse(item.Attributes.GetUserString("JJ.JewelCad.PartIndex"), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var index) || index < 0 || index >= objects.Length || !indexed.TryAdd(index, item)) return false;
        }
        ordered = Enumerable.Range(0, objects.Length).Select(i => indexed[i]).ToArray(); return true;
    }
}
