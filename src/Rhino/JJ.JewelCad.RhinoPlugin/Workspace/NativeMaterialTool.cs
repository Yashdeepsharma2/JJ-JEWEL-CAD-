using Eto.Forms;
using JJ.JewelCad.Domain.Materials;
using Rhino;
using Rhino.Commands;
using Rhino.DocObjects;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal static class NativeMaterialTool
{
    internal static Result Run(RhinoDoc document, JJ.JewelCad.Application.Cad.NativeMaterialProposal? proposed = null, MaterialAppearance? edited = null)
    {
        var plugin = JJJewelCadPlugin.Instance;
        var revision = plugin?.WorkspaceRevision(document);
        var targets = document.Objects.GetSelectedObjects(false, false).ToArray();
        if (revision is null || targets.Length is < 1 or > 200 || targets.Any(o => o.IsLocked || o.IsHidden || o.IsReference))
        { RhinoApp.WriteLine("Select 1–200 editable objects. Every target must pass preflight."); return Result.Failure; }
        var appearances = edited is null ? MaterialAppearanceCatalogue.CreateDefault().Latest.ToArray() : new[] { edited };
        using var dialog = new Dialog<bool> { Title = "JJ — assign actual Rhino material" };
        var picker = new DropDown(); foreach (var appearance in appearances) picker.Items.Add(appearance.Category + " / " + appearance.Name); picker.SelectedIndex = -1;
        if (proposed is not null)
        {
            picker.SelectedIndex = Array.FindIndex(appearances, a => a.Id == proposed.AppearanceId && a.Version == proposed.Version);
            if (picker.SelectedIndex < 0) { RhinoApp.WriteLine("Unknown exact appearance/version; no substitution."); return Result.Failure; }
        }
        var layout = NativePatternConnectorTools.Layout();
        layout.AddRow(new Label { Text = $"Assign a new isolated Rhino document material to {targets.Length} selected objects.\nExisting/shared materials and unrelated assignments are NOT edited. Appearance only: no composition/weight certification.\nRendered appearance depends on Rhino display mode; this is not a PBR/physical accuracy guarantee." }); layout.AddRow(picker);
        var approve = new Button { Text = "Approve material binding" }; var cancel = new Button { Text = "Cancel" };
        approve.Click += (_, _) => { if (picker.SelectedIndex >= 0) dialog.Close(true); }; cancel.Click += (_, _) => dialog.Close(false); dialog.AbortButton = cancel; layout.AddRow(cancel, approve); dialog.Content = layout;
        if (!dialog.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
        if (plugin!.WorkspaceRevision(document) != revision || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber ||
            targets.Any(o => document.Objects.FindId(o.Id) is not { IsLocked: false, IsHidden: false, IsReference: false })) return Result.Failure;
        var chosen = appearances[picker.SelectedIndex]; var shader = chosen.Shader;
        RhinoApp.WriteLine("Legacy shader approximation: metallic, transmission model, textures, dispersion, birefringence, fluorescence and measured BRDF are not mapped by this adapter. Roughness is approximated by legacy shine; the viewport overlay is not final rendering.");
        using var material = new Material { Name = "JJ " + chosen.Name + " " + Guid.NewGuid().ToString("N"),
            DiffuseColor = System.Drawing.Color.FromArgb(shader.Diffuse.Red, shader.Diffuse.Green, shader.Diffuse.Blue),
            Reflectivity = shader.Reflectivity, Transparency = shader.Transparency, IndexOfRefraction = shader.IndexOfRefraction,
            FresnelReflections = shader.FresnelReflections, Shine = (1 - shader.Roughness) * 255 };
        material.SetUserString("JJ.JewelCad.AppearanceId", chosen.Id); material.SetUserString("JJ.JewelCad.AppearanceVersion", chosen.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        material.SetUserString("JJ.JewelCad.AppearanceOnly", "true");
        material.SetUserString("JJ.JewelCad.Shader.v1", System.Text.Json.JsonSerializer.Serialize(shader));
        material.SetUserString("JJ.JewelCad.LegacyApproximation", "true");
        using var previewBodies = new NativePreparedGeometry();
        foreach (var target in targets)
        {
            if (target.Geometry is Rhino.Geometry.Brep brep) previewBodies.Parts.Add(brep.DuplicateBrep());
            else if (target.Geometry is Rhino.Geometry.Mesh mesh)
            {
                var body = Rhino.Geometry.Brep.CreateFromMesh(mesh, false);
                if (body is not null) previewBodies.Parts.Add(body);
            }
        }
        if (previewBodies.Parts.Count != targets.Length)
        { RhinoApp.WriteLine("Live material preview supports Brep/mesh targets only; no bindings changed."); return Result.Failure; }
        using (var shaded = new NativeGeometryPreview(document, previewBodies.Parts, material))
        using (var review = new Dialog<bool> { Title = "JJ — final rendered-material preview" })
        {
            var details = NativePatternConnectorTools.Layout(); details.AddRow(new Label { Text = "Actual Rhino shaded overlay of the selected appearance. Existing document materials remain unchanged until approval.\nDisplay-mode limitations apply; not measured BRDF/alloy certification." });
            var accept = new Button { Text = "Approve previewed material" }; var reject = new Button { Text = "Cancel" };
            accept.Click += (_, _) => review.Close(true); reject.Click += (_, _) => review.Close(false); review.AbortButton = reject;
            details.AddRow(reject, accept); review.Content = details; shaded.Show();
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
        }
        if (plugin.WorkspaceRevision(document) != revision || RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber) return Result.Failure;

        var originals = targets.ToDictionary(t => t.Id, t => t.Attributes.Duplicate());
        var changed = new List<Guid>(); var index = -1; var success = false; var uncertain = false;
        var undo = document.BeginUndoRecord("JJ actual material assignment");
        if (undo == 0) { foreach (var a in originals.Values) a.Dispose(); return Result.Failure; }
        try
        {
            index = document.Materials.Add(material); if (index < 0) throw new InvalidOperationException("Material table add refused.");
            foreach (var target in targets)
            {
                using var attributes = originals[target.Id].Duplicate(); attributes.MaterialIndex = index; attributes.MaterialSource = ObjectMaterialSource.MaterialFromObject;
                changed.Add(target.Id);
                if (!document.Objects.ModifyAttributes(target.Id, attributes, true)) throw new InvalidOperationException("Binding refused.");
                var current = document.Objects.FindId(target.Id);
                if (current is null || current.Attributes.MaterialIndex != index || current.Attributes.MaterialSource != ObjectMaterialSource.MaterialFromObject) throw new InvalidOperationException("Binding postcondition failed.");
            }
            success = true;
        }
        catch
        {
            foreach (var id in changed.AsEnumerable().Reverse())
                try { if (!document.Objects.ModifyAttributes(id, originals[id], true)) uncertain = true; } catch { uncertain = true; }
            if (index >= 0 && !uncertain) try { if (!document.Materials.DeleteAt(index)) uncertain = true; } catch { uncertain = true; }
        }
        finally
        {
            foreach (var a in originals.Values) a.Dispose();
            try { if (!document.EndUndoRecord(undo)) { success = false; uncertain = true; } } catch { success = false; uncertain = true; }
            document.Views.Redraw();
        }
        RhinoApp.WriteLine(success ? "Actual Rhino material table/object bindings applied. Physical composition remains unverified." : uncertain ? "Material failure with uncertain rollback; inspect document before retrying." : "Material assignment failed and was rolled back.");
        return success ? Result.Success : Result.Failure;
    }
}
