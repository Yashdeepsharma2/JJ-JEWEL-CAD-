using System.Globalization;
using System.Security.Cryptography;
using Eto.Drawing;
using Eto.Forms;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.AiDesign;
using Rhino;
using Rhino.Commands;
using Rhino.UI;

namespace JJ.JewelCad.RhinoPlugin.Workspace;

internal static class NativeRingAssemblyTool
{
    internal static Result Run(RhinoDoc document, bool edit, JewelleryDesignSpecification? proposal = null,
        string? expectedRevision = null, JewelleryEditTarget? proposedTarget = null)
    {
        var plugin = JJJewelCadPlugin.Instance; var revision = plugin?.WorkspaceRevision(document);
        if (plugin is null || revision is null || (expectedRevision is not null && expectedRevision != revision) ||
            document.ModelUnitSystem != UnitSystem.Millimeters) return Result.Failure;
        try
        {
            JewelleryDesignSpecification? before = null; ProngLayout priorLayout = ProngLayout.Uniform;
            IReadOnlyList<NativeAssemblySupport> supports = Array.Empty<NativeAssemblySupport>();
            if (edit)
            {
                var selected = document.Objects.GetSelectedObjects(false, false).Take(2).ToArray();
                if (selected.Length != 1 || !plugin.TryReadNativeAssembly(document, selected[0], out before, out priorLayout, out supports, out _) || before is null)
                { RhinoApp.WriteLine("Select exactly one supported connected-ring assembly object. No edit executed."); return Result.Failure; }
                if (proposal is not null && proposal.DesignId != before.DesignId) return Result.Failure;
            }
            using var editor = new AssemblySpecificationDialog(proposal ?? before, edit, priorLayout, proposedTarget, supports);
            if (!editor.ShowModal(RhinoEtoApp.MainWindow) || editor.Specification is null) return Result.Cancel;
            var spec = editor.Specification;
            if (proposal is not null && JewellerySpecificationJson.Serialize(spec) != JewellerySpecificationJson.Serialize(proposal))
            { RhinoApp.WriteLine("Provider proposal changed in review. Reject and regenerate rather than changing an AI approval target."); return Result.Failure; }
            var target = edit ? editor.Target : (JewelleryEditTarget?)null;
            JewelleryScopedEditPlan? plan = null;
            if (before is not null) plan = JewelleryScopedEdit.Plan(before, spec, target!.Value, revision, plugin.WorkspaceRevision(document) ?? string.Empty, true);
            using var review = new Dialog<bool> { Title = "JJ — connected ring / scoped edit approval" };
            var approve = new Button { Text = "Approve validated host attempt" }; var cancel = new Button { Text = "Cancel" };
            approve.Click += (_, _) => review.Close(true); cancel.Click += (_, _) => review.Close(false); review.AbortButton = cancel;
            var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
            layout.AddRow(new Label { Text = $"Design {spec.DesignId}; revision {revision}\n" +
                $"Layout: {editor.LayoutChoice}. Ring plane XZ, finger axis Y, stone local Z rotation then supplied XYZ placement.\n" +
                "Separate gemstone and one connected metal solid. Explicit supports reviewed below; none invented; disconnected metal or solid intersection rejects before mutation.\n" +
                "Alloy is requested metadata + display color only, not physical/render material certification.\n" +
                (plan is null ? "CREATE a new assembly; must not replace an existing design.\n" :
                    "SCOPED " + target + "; changed: " + string.Join(", ", plan.ChangedFields) + "\nLogical affected nodes (shank/setting share connected metal host): " + string.Join(", ", plan.AffectedComponentIds) + "\n") +
                "Full strict specification and assumptions are visible below. This is parameter review; final prepared-geometry approval follows.\nNot manufacturing/stone-fit certification." });
            layout.AddRow(new TextArea { Text = JewellerySpecificationJson.Serialize(spec), ReadOnly = true, Height = 240, Wrap = true });
            layout.AddRow(new TextArea { Text = AssemblySupportJson.Serialize(editor.Supports), ReadOnly = true, Height = 110 });
            layout.AddRow(cancel, approve); review.Content = layout;
            if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
            if (RhinoDoc.ActiveDoc?.RuntimeSerialNumber != document.RuntimeSerialNumber || plugin.WorkspaceRevision(document) != revision)
            { RhinoApp.WriteLine("Document changed during review; no assembly executed."); return Result.Failure; }
            var command = new NativeRingAssemblyCommand(document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture), revision,
                Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), DateTimeOffset.UtcNow.AddMinutes(1), spec, editor.LayoutChoice, true, target, editor.Supports);
            var result = plugin.ExecuteNativeAssembly(document, command, CancellationToken.None);
            RhinoApp.WriteLine(result.Message + $" Changed={result.GeometryChanged}; rollback-failed={result.RollbackFailed}.");
            return result.Succeeded ? Result.Success : Result.Failure;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException or OperationCanceledException)
        { RhinoApp.WriteLine("Assembly review refused: " + ex.Message); return Result.Failure; }
    }
}

internal sealed class AssemblySpecificationDialog : Dialog<bool>
{
    private readonly TextArea _json = new() { Height = 360, Wrap = true };
    private readonly TextArea _supports = new() { Height = 120, Wrap = true };
    internal IReadOnlyList<NativeAssemblySupport> Supports { get; private set; } = Array.Empty<NativeAssemblySupport>();
    private readonly DropDown _layout = new(); private readonly DropDown _target = new();
    private readonly CheckBox _reviewed = new() { Text = "I reviewed EVERY dimension, XYZ placement, inferred assumption and derived mixed-cut defaults." };
    internal JewelleryDesignSpecification? Specification { get; private set; }
    internal ProngLayout LayoutChoice => _layout.SelectedIndex == 1 ? ProngLayout.SixSidePairs : ProngLayout.Uniform;
    internal JewelleryEditTarget Target => (JewelleryEditTarget)_target.SelectedIndex;
    internal AssemblySpecificationDialog(JewelleryDesignSpecification? initial, bool edit, ProngLayout priorLayout, JewelleryEditTarget? proposedTarget, IReadOnlyList<NativeAssemblySupport> supports)
    {
        Title = edit ? "JJ — scoped assembly parameters" : "JJ — connected ring specification"; Resizable = true; MinimumSize = new Size(640, 600);
        _supports.Text = AssemblySupportJson.Serialize(supports); _supports.ReadOnly = edit;
        _json.Text = initial is null ? string.Empty : JewellerySpecificationJson.Serialize(initial);
        _layout.Items.Add("Uniform angular prongs"); _layout.Items.Add("SixSidePairs: 0/45/135/180/225/315 degrees");
        _layout.SelectedIndex = edit ? (int)priorLayout : -1; _layout.Enabled = !edit;
        foreach (var name in new[] { "Shank", "CentreStone (regenerates setting)", "Setting", "Material (metal only)", "Combined shank + setting (fixed stone/style/count/seat/grip)" }) _target.Items.Add(name);
        _target.SelectedIndex = proposedTarget.HasValue ? (int)proposedTarget.Value : -1; _target.Enabled = edit && !proposedTarget.HasValue;
        var error = new Label { Text = "Paste complete strict v1 JSON; no dimensions are filled or silently inferred here. Existing engines may reject the proposed connection." };
        var apply = new Button { Text = "Validate & separate approval" }; var cancel = new Button { Text = "Cancel" };
        apply.Click += (_, _) => {
            try
            {
                if (_reviewed.Checked != true || _layout.SelectedIndex < 0 || (edit && _target.SelectedIndex < 0))
                { error.Text = "Explicit layout/scope and full parameter review are required."; return; }
                var spec = JewellerySpecificationJson.Parse(_json.Text ?? string.Empty);
                _ = JewellerySpecificationCompiler.Compile(spec, true);
                if (LayoutChoice == ProngLayout.SixSidePairs && spec.ProngCount != 6) throw new ArgumentException("Side pairs requires six prongs.");
                Supports = AssemblySupportJson.Parse(_supports.Text ?? string.Empty);
                Specification = spec; Close(true);
            }
            catch (Exception ex) when (ex is ArgumentException or System.Text.Json.JsonException) { error.Text = ex.Message; }
        };
        cancel.Click += (_, _) => Close(false); AbortButton = cancel;
        var layout = new DynamicLayout { Padding = new Padding(12), DefaultSpacing = new Size(8, 8) };
        layout.AddRow(error); layout.AddRow(_json); layout.AddRow(new Label { Text = "Explicit prong layout" }, _layout);
        if (edit) layout.AddRow(new Label { Text = "Allowed edit scope" }, _target);
        layout.AddRow(new Label { Text = "Explicit supports (world mm), [] for none. Each object: baseXmm, baseYmm, baseZmm, topXmm, topYmm, topZmm, radiusMm.\nCapped cylinders must overlap shank/setting while clearing the gemstone. Scoped edits preserve support coordinates." });
        layout.AddRow(_supports);
        layout.AddRow(_reviewed); layout.AddRow(cancel, apply); Content = new Scrollable { Content = layout };
    }
}
