using JJ.JewelCad.AI;
using System.Globalization;
using System.Security.Cryptography;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Owned, prepared native output. Approval commits this exact geometry; preparation never changes the document.</summary>
internal sealed class NativePreparedGeometry : IDisposable
{
    internal Dictionary<string, string> SmartMetadata { get; } = new(StringComparer.Ordinal);
    internal List<Guid> CommittedIds { get; } = new();
    internal List<Brep> Parts { get; } = new();
    internal Guid? ReplacementId { get; set; }
    internal Brep? Original { get; set; }
    internal ObjectAttributes? AppearanceTemplate { get; set; }
    internal string Recipe { get; set; } = string.Empty;
    public void Dispose() { foreach (var brep in Parts) brep.Dispose(); Original?.Dispose(); AppearanceTemplate?.Dispose(); }
}
internal static class NativeFinishingReview
{
    private static readonly Dictionary<string, DateTimeOffset> Used = new(StringComparer.Ordinal);
    internal static bool ReviewAndCommit(RhinoDoc document, NativePreparedGeometry draft, string title, string revision, string details)
    {
        using var review = new Dialog<bool> { Title = "JJ — " + title };
        var approve = new Button { Text = "Approve & commit previewed geometry" }; var cancel = new Button { Text = "Cancel" };
        approve.Click += (_, _) => review.Close(true); cancel.Click += (_, _) => review.Close(false); review.AbortButton = cancel;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(new Label { Text = details + "\nBlue wires are real Rhino display-only preview, not document objects.\nCancel leaves the document unchanged. Not manufacturing certification." });
        layout.AddRow(new TextArea { Text = draft.Recipe, ReadOnly = true, Height = 130, Wrap = true });
        layout.AddRow(cancel, approve); review.Content = layout;
        using var preview = new NativeGeometryPreview(document, draft.Parts);
        preview.Show();
        var accepted = review.ShowModal(RhinoEtoApp.MainWindow);
        preview.Hide();
        if (!accepted) return false;
        var approval = new NativeMutationApproval(document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), revision,
            Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), DateTimeOffset.UtcNow.AddMinutes(1));
        return Commit(document, draft, approval, title);
    }
    private static bool Commit(RhinoDoc document, NativePreparedGeometry draft, NativeMutationApproval approval, string title)
    {
        var plugin = JJJewelCadPlugin.Instance;
        if (plugin is null || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber ||
            approval.DocumentId != document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture) ||
            approval.Revision != plugin.WorkspaceRevision(document) || approval.Deadline <= DateTimeOffset.UtcNow)
        { RhinoApp.WriteLine("Stale/wrong document or expired finishing approval. Nothing committed."); return false; }
        foreach (var key in Used.Where(p => p.Value <= DateTimeOffset.UtcNow).Select(p => p.Key).ToArray()) Used.Remove(key);
        if (Used.ContainsKey(approval.Token) || Used.Count >= 256) return false;
        Used.Add(approval.Token, approval.Deadline);
        if (draft.Recipe.Length > 64000 || draft.Parts.Count is < 1 or > 512 || draft.Parts.Any(b => !Valid(b))) return false;
        RhinoObject? target = null;
        if (draft.ReplacementId.HasValue)
        {
            target = document.Objects.FindId(draft.ReplacementId.Value);
            if (target is null || target.IsHidden || target.IsLocked || target.IsReference || draft.Original is null ||
                !GeometryBase.GeometryEquals(target.Geometry, draft.Original) || draft.Parts.Count != 1) return false;
        }
        var undo = document.BeginUndoRecord("JJ " + title);
        if (undo == 0) return false;
        var created = new List<Guid>();
        using var priorAttributes = target?.Attributes.Duplicate();
        var touched = false; var success = false; var rollbackFailed = false;
        var operationId=Guid.NewGuid();
        void WriteReceipt(Guid objectId)
        {
            var current=document.Objects.FindId(objectId)??throw new InvalidOperationException("Receipt target disappeared.");
            using var attributes=current.Attributes.Duplicate();
            const string key="JJ.JewelCad.Smart.ExecutionHistory.v1";
            var receipt=new CadExecutionReceipt(1,operationId,objectId,approval.DocumentId,approval.Revision,
                DateTimeOffset.UtcNow,title,document.ModelUnitSystem.ToString(),document.ModelAbsoluteTolerance,
                target is not null,true,"Object geometry matched approved prepared geometry before receipt write. This is NOT whole-transaction/undo completion, provider verification, collision or manufacturing evidence.");
            attributes.SetUserString(key,CadExecutionReceiptHistory.Append(attributes.GetUserString(key),receipt));
            if(!document.Objects.ModifyAttributes(objectId,attributes,true))throw new InvalidOperationException("Execution receipt write failed.");
        }

        try
        {
            if (target is not null)
            {
                touched = true;
                if (!document.Objects.Replace(target.Id, (GeometryBase)draft.Parts[0], false)) throw new InvalidOperationException("Replacement refused.");
                using var attributes = priorAttributes!.Duplicate();
                attributes.SetUserString("JJ.JewelCad.Finishing.Recipe.v1", draft.Recipe);
                foreach (var tag in draft.SmartMetadata)
                    if (tag.Key.StartsWith("JJ.JewelCad.Smart.", StringComparison.Ordinal)) attributes.SetUserString(tag.Key, tag.Value);
                attributes.SetUserString("JJ.JewelCad.DerivationInvalidated", "Finishing changed the source Brep; parametric regeneration requires deliberate recovery.");
                if (!document.Objects.ModifyAttributes(target.Id, attributes, true)) throw new InvalidOperationException("Metadata refused.");
                var current = document.Objects.FindId(target.Id);
                if (current is null || !GeometryBase.GeometryEquals(current.Geometry, draft.Parts[0])) throw new InvalidOperationException("Replacement postcondition failed.");
                WriteReceipt(target.Id);
            }
            else
            {
                var design = Guid.NewGuid().ToString("D");
                foreach (var part in draft.Parts)
                {
                    using var attributes = new ObjectAttributes { Name = title };
                    if (draft.AppearanceTemplate is { } template)
                    {
                        attributes.LayerIndex = template.LayerIndex; attributes.MaterialIndex = template.MaterialIndex;
                        attributes.MaterialSource = template.MaterialSource; attributes.ObjectColor = template.ObjectColor; attributes.ColorSource = template.ColorSource;
                    }
                    attributes.SetUserString("JJ.JewelCad.Managed", "1"); attributes.SetUserString("JJ.JewelCad.Category", "NativeFinishing");
                    attributes.SetUserString("JJ.JewelCad.DesignId", design); attributes.SetUserString("JJ.JewelCad.ComponentId", Guid.NewGuid().ToString("D"));
                    attributes.SetUserString("JJ.JewelCad.Finishing.Recipe.v1", draft.Recipe);
                    foreach (var tag in draft.SmartMetadata)
                        if (tag.Key.StartsWith("JJ.JewelCad.Smart.", StringComparison.Ordinal)) attributes.SetUserString(tag.Key, tag.Value);
                    var id = document.Objects.AddBrep(part, attributes);
                    if (id == Guid.Empty) throw new InvalidOperationException("Add refused.");
                    created.Add(id); touched = true;
                    var current = document.Objects.FindId(id);
                    if (current is null || !GeometryBase.GeometryEquals(current.Geometry, part)) throw new InvalidOperationException("Add postcondition failed.");
                    WriteReceipt(id);
                }
            }
            success = true;
        }
        catch (Exception)
        {
            foreach (var id in created.AsEnumerable().Reverse())
                try { if (!document.Objects.Delete(id, true)) rollbackFailed = true; } catch { rollbackFailed = true; }
            if (target is not null && touched)
                try
                {
                    if (!document.Objects.Replace(target.Id, (GeometryBase)draft.Original!, false) ||
                        !document.Objects.ModifyAttributes(target.Id, priorAttributes!, true)) rollbackFailed = true;
                    var restored = document.Objects.FindId(target.Id);
                    if (restored is null || !GeometryBase.GeometryEquals(restored.Geometry, draft.Original)) rollbackFailed = true;
                }
                catch { rollbackFailed = true; }
        }
        finally
        {
            try { if (!document.EndUndoRecord(undo)) { success = false; rollbackFailed = true; } } catch { success = false; rollbackFailed = true; }
            try { document.Views.Redraw(); } catch { /* geometry outcome remains explicit */ }
        }
        if (success) { draft.CommittedIds.Clear(); draft.CommittedIds.AddRange(target is null ? created : new[] { target.Id }); }
        RhinoApp.WriteLine(success ? "Previewed geometry committed; inspect actual editable solids before use." :
            rollbackFailed ? "PARTIAL/UNCERTAIN finishing failure. Inspect Rhino and recover before retrying." : "Finishing refused/rolled back; no successful commit.");
        return success;
    }
    internal static bool Valid(Brep brep)
    {
        if (!brep.IsValid || !brep.IsSolid) return false;
        if (brep.SolidOrientation == BrepSolidOrientation.Inward) brep.Flip();
        using var volume = VolumeMassProperties.Compute(brep);
        return brep.SolidOrientation == BrepSolidOrientation.Outward && volume is not null && double.IsFinite(volume.Volume) && volume.Volume > 0;
    }
}
