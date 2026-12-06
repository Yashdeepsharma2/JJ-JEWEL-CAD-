using System.Globalization;
using System.Drawing;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using JJ.JewelCad.RhinoPlugin.Workspace;

namespace JJ.JewelCad.RhinoPlugin;

internal sealed record NativeAssemblyResult(bool Succeeded, bool GeometryChanged, bool RollbackFailed, string Message);

/// <summary>Native composite transaction boundary. Stable two-object representation: connected metal + separate stone.
/// Component parameters remain versioned/editable; unrelated document geometry is never enumerated for deletion.</summary>
internal sealed class RhinoRingAssemblyService
{
    internal const string Category = "ConnectedRingAssembly";
    internal const string SpecKey = "JJ.JewelCad.Assembly.Spec.v1";
    internal const string SupportsKey = "JJ.JewelCad.Assembly.Supports.v1";
    internal const string LayoutKey = "JJ.JewelCad.Assembly.Layout.v1";
    private const string NodesKey = "JJ.JewelCad.Assembly.LogicalNodes.v1";
    private const string RoleKey = "JJ.JewelCad.Assembly.Role";
    private readonly DocumentRevisionTracker _revisions;
    private readonly Dictionary<string, DateTimeOffset> _usedApprovals = new(StringComparer.Ordinal);
    public RhinoRingAssemblyService(DocumentRevisionTracker revisions) => _revisions = revisions;

    private static RhinoObject[] Find(RhinoDoc document, Guid design) => document.Objects.GetObjectList(
        new ObjectEnumeratorSettings { ActiveObjects = true, NormalObjects = true, LockedObjects = true, HiddenObjects = true, ReferenceObjects = true })
        .Where(o => Guid.TryParse(o.Attributes.GetUserString("JJ.JewelCad.DesignId"), out var id) && id == design).ToArray();

    internal bool TryRead(RhinoDoc document, RhinoObject selected, out JewelleryDesignSpecification? specification,
        out ProngLayout layout, out IReadOnlyList<NativeAssemblySupport> supports, out string error)
    {
        supports = Array.Empty<NativeAssemblySupport>();
        specification = null; layout = ProngLayout.Uniform; error = "Select a supported managed connected-ring assembly.";
        try
        {
            if (!Guid.TryParse(selected.Attributes.GetUserString("JJ.JewelCad.DesignId"), out var design)) return false;
            var objects = Find(document, design);
            if (objects.Length != 2 || objects.Any(o => o.Attributes.GetUserString("JJ.JewelCad.Managed") != "1" ||
                o.Attributes.GetUserString("JJ.JewelCad.Category") != Category || o.IsLocked || o.IsHidden || o.IsReference || o.Geometry is not Brep)) return false;
            if (objects.Count(o => o.Attributes.GetUserString(RoleKey) == "metal") != 1 ||
                objects.Count(o => o.Attributes.GetUserString(RoleKey) == "stone") != 1) return false;
            var json = objects[0].Attributes.GetUserString(SpecKey);
            var layoutText = objects[0].Attributes.GetUserString(LayoutKey);
            var supportJson = objects[0].Attributes.GetUserString(SupportsKey);
            if (supportJson is null || objects.Any(o => o.Attributes.GetUserString(SupportsKey) != supportJson)) return false;
            supports = AssemblySupportJson.Parse(supportJson);
            if (json is null || objects.Any(o => o.Attributes.GetUserString(SpecKey) != json || o.Attributes.GetUserString(LayoutKey) != layoutText)) return false;
            if (!Enum.TryParse(layoutText, out layout) || !Enum.IsDefined(typeof(ProngLayout), layout)) return false;
            specification = JewellerySpecificationJson.Parse(json);
            if (specification.DesignId != design) { specification = null; return false; }
            foreach (var item in objects)
                if (item.Attributes.GetUserString("JJ.JewelCad.ComponentId") != ComponentId(design, item.Attributes.GetUserString(RoleKey)!) ||
                    item.Attributes.GetUserString(NodesKey) != string.Join("|", LogicalNodes(design, item.Attributes.GetUserString(RoleKey)!, supports.Count)))
                { specification = null; return false; }
            error = string.Empty; return true;
        }
        catch (Exception ex) when (ex is ArgumentException or System.Text.Json.JsonException)
        { specification = null; return false; }
    }

    internal NativeAssemblyResult Execute(RhinoDoc document, NativeRingAssemblyCommand request, CancellationToken cancellationToken)
    {
        if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || document.ModelUnitSystem != UnitSystem.Millimeters ||
            request.DocumentId != document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture) ||
            request.Revision != _revisions.GetRevision(document) || request.Deadline <= DateTimeOffset.UtcNow)
            return Fail("Wrong/stale document, expired approval or non-millimetre document. Nothing changed.");
        foreach (var expired in _usedApprovals.Where(p => p.Value <= DateTimeOffset.UtcNow).Select(p => p.Key).ToArray()) _usedApprovals.Remove(expired);
        if (_usedApprovals.ContainsKey(request.ApprovalId) || _usedApprovals.Count >= 256) return Fail("Approval already used or host approval capacity reached.");
        _usedApprovals.Add(request.ApprovalId, request.Deadline); // consume on attempt, including ambiguous failure
        if (!double.IsFinite(document.ModelAbsoluteTolerance) || document.ModelAbsoluteTolerance < 0.000001 || document.ModelAbsoluteTolerance > 0.01)
            return Fail("Assembly requires an explicit millimetre document tolerance in [0.000001, 0.01]. No units/tolerance changed.");
        var spec = request.Specification;
        var existing = Find(document, spec.DesignId);
        JewelleryDesignSpecification? before = null; ProngLayout priorLayout = request.Layout;
        IReadOnlyList<NativeAssemblySupport> priorSupports = request.Supports;
        if (request.EditTarget is null && existing.Length != 0) return Fail("Design identity already exists; create cannot overwrite it.");
        if (request.EditTarget.HasValue)
        {
            if (existing.Length == 0 || !TryRead(document, existing[0], out before, out priorLayout, out priorSupports, out _) || before is null)
                return Fail("Missing, locked, ambiguous or invalid persisted assembly; no edit executed.");
            if (!priorSupports.SequenceEqual(request.Supports)) return Fail("Scoped edits cannot change explicit support coordinates. Re-review an assembly-level support change separately.");
            if (priorLayout != request.Layout) return Fail("A scoped edit cannot change assembly layout. Use the existing reviewed layout.");
            try
            {
                var plan = JewelleryScopedEdit.Plan(before, spec, request.EditTarget.Value, request.Revision, _revisions.GetRevision(document), request.AssumptionsApproved);
                foreach (var node in plan.AffectedComponentIds.Concat(plan.PreservedComponentIds))
                    if (existing.Count(o => (o.Attributes.GetUserString(NodesKey) ?? string.Empty).Split('|').Contains(node, StringComparer.Ordinal)) != 1)
                        return Fail("Logical component node does not resolve uniquely to the persisted assembly host objects.");
            }
            catch (ArgumentException ex) { return Fail(ex.Message); }
        }
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            // Independently verify baseline geometry against its persisted recipe. Manual transforms/edits are not overwritten.
            if (before is not null)
            {
                using var baseline = RhinoRingAssemblyGeometry.Build(before, priorLayout, document.ModelAbsoluteTolerance, cancellationToken, priorSupports);
                if (existing.Any(o => !GeometryBase.GeometryEquals(o.Geometry,
                    o.Attributes.GetUserString(RoleKey) == "metal" ? baseline.Metal : baseline.Stone)))
                    return Fail("Assembly geometry differs from persisted baseline. Refresh/recover deliberately; no overwrite.");
            }
            using var built = RhinoRingAssemblyGeometry.Build(spec, request.Layout, document.ModelAbsoluteTolerance, cancellationToken, request.Supports);
            if (request.Deadline <= DateTimeOffset.UtcNow || request.Revision != _revisions.GetRevision(document) || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber)
                return Fail("Document changed during assembly preparation; nothing committed.");
            cancellationToken.ThrowIfCancellationRequested();
            if (!Workspace.NativeHostPreviewApproval.Review(document, new[] { built.Metal, built.Stone }, "Connected ring", JewellerySpecificationJson.Serialize(spec), cancellationToken) ||
                request.Deadline <= DateTimeOffset.UtcNow || request.Revision != _revisions.GetRevision(document))
                return Fail("Geometry approval cancelled, expired or stale; nothing committed.");
            var undo = document.BeginUndoRecord(before is null ? "JJ create connected ring" : "JJ scoped ring edit");
            if (undo == 0) return Fail("Rhino cannot open undo record; nothing changed.");
            var created = new List<Guid>();
            var backups = new List<(Guid Id, GeometryBase Geometry, ObjectAttributes Attributes)>();
            var touched = false; var rollbackFailed = false; var success = false; var message = "Assembly operation failed.";
            try
            {
                var json = JewellerySpecificationJson.Serialize(spec);
                foreach (var role in new[] { "metal", "stone" })
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var geometry = role == "metal" ? built.Metal : built.Stone;
                    if (before is null)
                    {
                        using var attributes = Attributes(spec, request.Layout, json, role, request.Supports);
                        var id = document.Objects.AddBrep(geometry, attributes);
                        if (id == Guid.Empty) throw new InvalidOperationException("Rhino rejected an assembly object.");
                        created.Add(id); touched = true;
                    }
                    else
                    {
                        var item = existing.Single(o => o.Attributes.GetUserString(RoleKey) == role);
                        // Stone geometry stays untouched for shank/setting/material edits. Only shared spec metadata changes.
                        var replace = role == "metal" || request.EditTarget == JewelleryEditTarget.CentreStone;
                        if (request.EditTarget == JewelleryEditTarget.Material) replace = false;
                        backups.Add((item.Id, item.Geometry.Duplicate(), item.Attributes.Duplicate()));
                        if (replace)
                        {
                            touched = true;
                            if (!document.Objects.Replace(item.Id, (GeometryBase)geometry, false)) throw new InvalidOperationException("Assembly replacement failed.");
                        }
                        using var attributes = item.Attributes.Duplicate();
                        attributes.SetUserString(SpecKey, json); attributes.SetUserString(LayoutKey, request.Layout.ToString());
                        attributes.SetUserString(SupportsKey, AssemblySupportJson.Serialize(request.Supports));
                        if (role == "metal") SetMetal(attributes, spec);
                        touched = true;
                        if (!document.Objects.ModifyAttributes(item.Id, attributes, true)) throw new InvalidOperationException("Assembly metadata update failed.");
                    }
                }
                cancellationToken.ThrowIfCancellationRequested();
                var committed = Find(document, spec.DesignId);
                if (committed.Length != 2 || !TryRead(document, committed[0], out var persisted, out var persistedLayout, out var persistedSupports, out _) ||
                    persisted is null || JewellerySpecificationJson.Serialize(persisted) != json || persistedLayout != request.Layout ||
                    !persistedSupports.SequenceEqual(request.Supports) ||
                    committed.Any(o => !GeometryBase.GeometryEquals(o.Geometry, o.Attributes.GetUserString(RoleKey) == "metal" ? built.Metal : built.Stone)) ||
                    (before is not null && !committed.Select(o => o.Id).OrderBy(id => id).SequenceEqual(existing.Select(o => o.Id).OrderBy(id => id))))
                    throw new InvalidOperationException("Assembly post-condition/identity verification failed.");
                success = true; message = "Connected metal and separate visual gemstone committed. Not a certified manufacturing fit.";
            }
            catch (Exception)
            {
                foreach (var id in created.AsEnumerable().Reverse())
                    try { if (!document.Objects.Delete(id, true)) rollbackFailed = true; } catch { rollbackFailed = true; }
                foreach (var prior in backups.AsEnumerable().Reverse())
                {
                    try
                    {
                        if (!document.Objects.Replace(prior.Id, prior.Geometry, false)) rollbackFailed = true;
                        if (!document.Objects.ModifyAttributes(prior.Id, prior.Attributes, true)) rollbackFailed = true;
                        var restored = document.Objects.FindId(prior.Id);
                        if (restored is null || !GeometryBase.GeometryEquals(restored.Geometry, prior.Geometry) ||
                            restored.Attributes.GetUserString(SpecKey) != prior.Attributes.GetUserString(SpecKey) ||
                            restored.Attributes.GetUserString(SupportsKey) != prior.Attributes.GetUserString(SupportsKey) ||
                            restored.Attributes.ObjectColor != prior.Attributes.ObjectColor)
                            rollbackFailed = true;
                    }
                    catch { rollbackFailed = true; }
                }
                message = rollbackFailed ? "PARTIAL FAILURE: rollback was not complete. Inspect Rhino and undo/recover before retrying." :
                    "Assembly commit failed/canceled; staged changes were rolled back. Re-review before retrying.";
            }
            finally
            {
                foreach (var backup in backups) { backup.Geometry.Dispose(); backup.Attributes.Dispose(); }
                try { if (!document.EndUndoRecord(undo)) { success = false; rollbackFailed = true; message = "Undo finalization was refused; inspect document before retrying."; } } catch { success = false; rollbackFailed = true; message = "Undo finalization failed; inspect document before any retry."; }
                try { document.Views.Redraw(); } catch { message += " View redraw failed; inspect host."; }
            }
            return new NativeAssemblyResult(success, success || (touched && rollbackFailed), rollbackFailed, message);
        }
        catch (OperationCanceledException) { return Fail("Assembly preparation canceled; nothing committed."); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ArithmeticException)
        { return Fail("Assembly preparation refused: " + ex.Message); }
    }
    private static NativeAssemblyResult Fail(string error) => new(false, false, false, error);
    private static string ComponentId(Guid design, string role)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(design.ToString("N") + "/" + role));
        return new Guid(bytes.Take(16).ToArray()).ToString("D");
    }
    private static IReadOnlyList<string> LogicalNodes(Guid design, string role, int supportCount)
    {
        var prefix = design.ToString("N") + "/";
        return role == "stone" ? new[] { prefix + "centre" } :
            new[] { prefix + "shank", prefix + "setting" }.Concat(Enumerable.Range(0, supportCount).Select(i => prefix + "support/" + i)).ToArray();
    }
    private static ObjectAttributes Attributes(JewelleryDesignSpecification spec, ProngLayout layout, string json, string role, IReadOnlyList<NativeAssemblySupport> supports)
    {
        var attributes = new ObjectAttributes { Name = spec.Name + " " + role, ColorSource = ObjectColorSource.ColorFromObject };
        attributes.SetUserString("JJ.JewelCad.Managed", "1"); attributes.SetUserString("JJ.JewelCad.DesignId", spec.DesignId.ToString("D"));
        attributes.SetUserString("JJ.JewelCad.ComponentId", ComponentId(spec.DesignId, role)); attributes.SetUserString("JJ.JewelCad.Category", Category);
        attributes.SetUserString(NodesKey, string.Join("|", LogicalNodes(spec.DesignId, role, supports.Count)));
        attributes.SetUserString(SupportsKey, AssemblySupportJson.Serialize(supports));
        attributes.SetUserString(RoleKey, role); attributes.SetUserString(SpecKey, json); attributes.SetUserString(LayoutKey, layout.ToString());
        if (role == "metal") SetMetal(attributes, spec); else attributes.ObjectColor = Color.LightCyan;
        return attributes;
    }
    private static void SetMetal(ObjectAttributes attributes, JewelleryDesignSpecification spec)
    {
        attributes.SetUserString("JJ.JewelCad.DesignMetal", spec.Metal.ToString());
        attributes.SetUserString("JJ.JewelCad.PurityFraction", spec.PurityFraction.ToString("R", CultureInfo.InvariantCulture));
        attributes.SetUserString("JJ.JewelCad.MaterialStatus", "Requested alloy metadata + display color only; no physical/render certification");
        attributes.ObjectColor = spec.Metal switch { DesignMetal.YellowGold => Color.Goldenrod, DesignMetal.RoseGold => Color.RosyBrown,
            DesignMetal.WhiteGold => Color.Gainsboro, DesignMetal.Platinum => Color.Silver, _ => Color.LightGray };
    }
}
