using System.Text.Json;
using Eto.Forms;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Text;
using Rhino;
using Rhino.Commands;
using Rhino.Geometry;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;
internal static class NativeTextTool
{
    internal static Result Run(RhinoDoc document, bool engrave, bool emboss = false, bool nameplate = false, JJ.JewelCad.Application.Cad.NativeTextProposal? proposed = null, JJ.JewelCad.Application.Cad.NativeNameplateProposal? proposedPlate = null)
    {
        var modifiesHost = engrave || emboss;
        var revision = JJJewelCadPlugin.Instance?.WorkspaceRevision(document);
        if (revision is null || document.ModelUnitSystem != UnitSystem.Millimeters) return Result.Failure;
        var selection = document.Objects.GetSelectedObjects(false, false).Take(2).ToArray();
        var target = modifiesHost && selection.Length == 1 ? selection[0] : null;
        if (modifiesHost && (target is null || target.IsLocked || target.IsHidden || target.IsReference || target.Geometry is not Brep { IsSolid: true }))
        { RhinoApp.WriteLine("Select one editable solid Brep to engrave."); return Result.Failure; }
        try
        {
            var catalogue = RhinoTextFontProvider.CreateSystemCatalogue();
            var fonts = catalogue.All.Where(f => f.IsAvailable).ToArray();
            using var dialog = new Dialog<bool> { Title = nameplate ? "JJ — nameplate" : emboss ? "JJ — planar emboss" : engrave ? "JJ — planar engraving" : "JJ — solid lettering" };
            var layout = NativePatternConnectorTools.Layout();
            var content = new TextBox { PlaceholderText = "Enter actual lettering (no sample content inserted)" };
            var face = new DropDown(); foreach (var font in fonts) face.Items.Add(font.FamilyName + " / " + font.StyleName); face.SelectedIndex = -1;
            var size = NativePatternConnectorTools.Field(0.8, 120, 5); var depth = NativePatternConnectorTools.Field(0.02, 20, 0.4);
            var x = NativePatternConnectorTools.Field(-1000, 1000, 0); var y = NativePatternConnectorTools.Field(-1000, 1000, 0); var z = NativePatternConnectorTools.Field(-1000, 1000, 0);
            var angle = NativePatternConnectorTools.Field(-360, 360, 0);
            var placementMode = new DropDown(); placementMode.Items.Add("Planar XY"); placementMode.Items.Add("Cylinder around world Z axis"); placementMode.SelectedIndex = 0;
            var radius = NativePatternConnectorTools.Field(2, 200, 10); var centreAngle = NativePatternConnectorTools.Field(-360, 360, 0);
            if (!nameplate) { layout.AddRow(placementMode); layout.AddRow(new Label { Text = "Cylinder radius / centre angle (mm / degrees); XYZ = cylinder axis origin, local text Y = axial height" }, radius, centreAngle); }
            var note = new Label { Text = "Explicit world XY placement; no automatic host projection/bounding-box lift. Review all defaults.\n" + (engrave ? "Planar: Z is cutter top, cutter goes down. Cylinder: radius is cutter outer surface, depth goes radially inward. ALL letters must intersect the host. Cylindrical mode uses explicit world-Z axis and radius; no surface fitting." : "Z is lettering base. Separate closed letter bodies; disconnected dots/islands may be refused.") };
            layout.AddRow(note); layout.AddRow(content); layout.AddRow(face); layout.AddRow(new Label { Text = "Font size / depth (mm)" }, size, depth);
            layout.AddRow(new Label { Text = "World X/Y/Z (mm)" }, x, y, z); layout.AddRow(new Label { Text = "Rotation (degrees)" }, angle);
            var outline = new DropDown(); foreach (var item in Enum.GetNames(typeof(NameplateOutline))) outline.Items.Add(item); outline.SelectedIndex = -1;
            var attachment = new DropDown(); foreach (var item in Enum.GetNames(typeof(NameplateAttachment))) attachment.Items.Add(item); attachment.SelectedIndex = -1;
            var plateThickness = NativePatternConnectorTools.Field(0.3, 8, 0.8); var border = NativePatternConnectorTools.Field(0.3, 10, 0.9);
            var plateLength = NativePatternConnectorTools.Field(0, 200, 0); var plateWidth = NativePatternConnectorTools.Field(0, 100, 0);
            var corner = NativePatternConnectorTools.Field(0, 20, 0); var hole = NativePatternConnectorTools.Field(0.4, 6, 1.2);
            if (nameplate)
            {
                layout.AddRow(new Label { Text = "Nameplate: choose outline/attachment explicitly; raised text. 0 length/width = text-derived sizing, disclosed in final preview. World Z is plate base." });
                layout.AddRow(outline, attachment); layout.AddRow(new Label { Text = "Plate thickness / border (mm)" }, plateThickness, border);
                layout.AddRow(new Label { Text = "Length / width (0 = derive, mm)" }, plateLength, plateWidth);
                layout.AddRow(new Label { Text = "Corner radius / chain opening (mm)" }, corner, hole);
            }
            proposed ??= proposedPlate?.Text;
            if (proposed is not null)
            {
                if (string.IsNullOrWhiteSpace(proposed.Content) || proposed.Content.Length > 80) throw new ArgumentException("Proposal requires 1–80 actual text characters.");
                var proposedFace = Array.FindIndex(fonts, f => f.FamilyName == proposed.FontFamily && f.StyleName == proposed.FontStyle);
                if (proposedFace < 0) throw new ArgumentException("Exact proposed font face is not installed. Choose a new available face explicitly in a fresh manual request.");
                void Set(NumericStepper field, double value)
                {
                    if (!double.IsFinite(value) || value < field.MinValue || value > field.MaxValue) throw new ArgumentException("Proposed dimension is outside native bounds; no clamping.");
                    field.Value = value;
                    if (Math.Abs(field.Value - value) > 1e-9) throw new ArgumentException("Native parameter precision would change proposal; revise explicitly.");
                }
                if (Math.Abs(proposed.FlatteningToleranceMm - 0.01) > 1e-12) throw new ArgumentException("This native adapter uses the explicitly disclosed 0.01 mm flattening tolerance; revise proposal rather than silently changing it.");
                content.Text = proposed.Content; face.SelectedIndex = proposedFace;
                Set(size, proposed.SizeMm); Set(depth, proposed.DepthMm); Set(x, proposed.OriginXmm); Set(y, proposed.OriginYmm); Set(z, proposed.OriginZmm); Set(angle, proposed.RotationDegrees);
                if (proposedPlate is not null)
                {
                    if (!Enum.IsDefined(typeof(NameplateOutline), proposedPlate.Outline) || !Enum.IsDefined(typeof(NameplateAttachment), proposedPlate.Attachment)) throw new ArgumentException("Invalid nameplate style.");
                    outline.SelectedIndex = (int)proposedPlate.Outline; attachment.SelectedIndex = (int)proposedPlate.Attachment;
                    Set(plateThickness, proposedPlate.PlateThicknessMm); Set(border, proposedPlate.BorderMm); Set(plateLength, proposedPlate.LengthMm);
                    Set(plateWidth, proposedPlate.WidthMm); Set(corner, proposedPlate.CornerRadiusMm); Set(hole, proposedPlate.ChainHoleDiameterMm);
                }
            }
            layout.AddRow(new Label { Text = "Outline flattening tolerance = 0.01 mm (explicit fixed native adapter parameter)." });
            var apply = new Button { Text = "Build preview" }; var cancel = new Button { Text = "Cancel" };
            apply.Click += (_, _) => { if (string.IsNullOrWhiteSpace(content.Text) || content.Text.Length > 80 || face.SelectedIndex < 0 || (nameplate && (outline.SelectedIndex < 0 || attachment.SelectedIndex < 0))) { note.Text = "Enter 1–80 characters and select a font explicitly."; return; } dialog.Close(true); };
            cancel.Click += (_, _) => dialog.Close(false); dialog.AbortButton = cancel; layout.AddRow(cancel, apply); dialog.Content = layout;
            if (!dialog.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            var descriptor = fonts[face.SelectedIndex];
            var request = new RhinoTextRequest(RhinoTextOperationKind.CreateSolid, Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"), content.Text,
                descriptor.FamilyName, descriptor.StyleName, sizeMillimeters: size.Value, depthMillimeters: depth.Value, rotationDegrees: nameplate ? 0 : angle.Value,
                originX: x.Value, originY: y.Value, originZ: z.Value, placement: placementMode.SelectedIndex == 1 && !nameplate ? RhinoTextPlacement.Cylindrical : RhinoTextPlacement.Planar,
                radiusMillimeters: radius.Value, arcCentreAngleDegrees: centreAngle.Value, relief: engrave ? RhinoTextRelief.Recessed : RhinoTextRelief.Raised);
            var validation = request.Validate(); if (validation is not null) throw new ArgumentException(validation);
            var library = new RhinoTextFontLibrary(catalogue, RhinoTextFontProvider.ReadFontFile);
            if (!library.TryResolve(descriptor.FamilyName, descriptor.StyleName, out var fontSource, out var resolution, out var error) ||
                fontSource is null || resolution.WasSubstituted) throw new ArgumentException(error ?? "Font substitution refused; choose an available exact face.");
            if (nameplate)
            {
                var spec = new NameplateSpecification(content.Text, (NameplateOutline)outline.SelectedIndex, plateThickness.Value, border.Value,
                    (NameplateAttachment)attachment.SelectedIndex, true, depth.Value, corner.Value, plateLength.Value, plateWidth.Value, 0, hole.Value);
                var generated = NameplateEngine.Build(spec, RhinoTextGeometryEngine.ToText(request), fontSource, request.FlatteningToleranceMillimeters);
                if (generated.Plate is null || generated.Issues.Any(i => i.Severity == GeometryValidationSeverity.Error)) throw new ArgumentException(RhinoTextGeometryEngine.FirstError(generated.Issues) ?? "No plate generated.");
                using var prepared = new NativePreparedGeometry { Recipe = JsonSerializer.Serialize(new { Request = request, Specification = spec, RotationDegrees = angle.Value, generated.LengthMillimeters, generated.WidthMillimeters }) };
                var bodies = new[] { generated.Plate }.Concat(generated.Letters.Select(l => l.Mesh)).Concat(generated.Attachments);
                foreach (var mesh in bodies)
                {
                    var brep = RhinoTextGeometryEngine.ToSolidBrep(document, mesh); if (brep is null) throw new ArgumentException("Invalid nameplate part."); prepared.Parts.Add(brep);
                    if (!brep.Transform(Transform.Rotation(angle.Value * Math.PI / 180, Vector3d.ZAxis, Point3d.Origin)) ||
                        !brep.Transform(Transform.Translation(x.Value, y.Value, z.Value)) || !NativeFinishingReview.Valid(brep)) throw new ArgumentException("Invalid positioned nameplate solid.");
                }
                return NativeFinishingReview.ReviewAndCommit(document, prepared, "Nameplate", revision,
                    "Raised lettering, plate and attachments are independent solids, not a fused manufacturing-ready body.\n" + string.Join("\n", generated.Issues.Select(i => i.Message))) ? Result.Success : Result.Cancel;
            }
            var lettering = RhinoTextGeometryEngine.BuildLettering(request, RhinoTextGeometryEngine.ToText(request), fontSource);
            if (!lettering.Succeeded) throw new ArgumentException(RhinoTextGeometryEngine.FirstError(lettering.Issues) ?? "Lettering engine refused.");
            using var cutters = new NativePreparedGeometry();
            foreach (var letter in lettering.Letters)
            {
                var brep = RhinoTextGeometryEngine.ToSolidBrep(document, letter.Mesh);
                if (brep is null) throw new ArgumentException("A letter cannot become a Rhino solid."); cutters.Parts.Add(brep);
                // Recessed domain output is local XY; ToText already applies layout rotation exactly once.
                if (engrave && request.Placement == RhinoTextPlacement.Planar && !brep.Transform(Transform.Translation(x.Value, y.Value, z.Value))) throw new ArgumentException("Text positioning failed.");
                if (!NativeFinishingReview.Valid(brep)) throw new ArgumentException("A letter is not a valid closed outward solid.");
            }
            using var draft = new NativePreparedGeometry { Recipe = JsonSerializer.Serialize(new { Kind = engrave ? "Engraving" : emboss ? "Emboss" : "SolidText", Request = request, HostId = target?.Id }) };
            if (!modifiesHost)
            {
                draft.Parts.AddRange(cutters.Parts); cutters.Parts.Clear();
            }
            else
            {
                draft.ReplacementId = target!.Id; draft.Original = ((Brep)target.Geometry).DuplicateBrep();
                var working = draft.Original.DuplicateBrep();
                try
                {
                    foreach (var cutter in cutters.Parts)
                    {
                        using var before = VolumeMassProperties.Compute(working);
                        var results = engrave ? Brep.CreateBooleanDifference(working, cutter, document.ModelAbsoluteTolerance) : Brep.CreateBooleanUnion(new[] { working, cutter }, document.ModelAbsoluteTolerance);
                        if (results is null || results.Length != 1)
                        { if (results is not null) foreach (var r in results) r.Dispose(); throw new ArgumentException("Engraving failed/split the host; no letters committed."); }
                        var next = results[0];
                        using var after = VolumeMassProperties.Compute(next);
                        if (!NativeFinishingReview.Valid(next) || before is null || after is null || (engrave ? after.Volume >= before.Volume - Math.Pow(document.ModelAbsoluteTolerance, 3) : after.Volume <= before.Volume + Math.Pow(document.ModelAbsoluteTolerance, 3)))
                        { next.Dispose(); throw new ArgumentException("Every letter must change host volume in the requested direction. Adjust explicit position/depth."); }
                        working.Dispose(); working = next;
                    }
                    draft.Parts.Add(working); working = null!;
                }
                finally { working?.Dispose(); }
            }
            return NativeFinishingReview.ReviewAndCommit(document, draft, engrave ? "Reviewed engraving" : emboss ? "Reviewed emboss" : "Solid text", revision,
                string.Join("\n", lettering.Issues.Select(i => i.Message)) + (modifiesHost ? "\nHost ID retained; parametric regeneration baseline will become stale." : "\nIndependent letter solids.")) ? Result.Success : Result.Cancel;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.IO.IOException)
        { RhinoApp.WriteLine("Text refused: " + ex.Message); return Result.Failure; }
    }
}
