using System.Globalization;
using System.Security.Cryptography;
using Eto.Forms;
using JJ.JewelCad.Application.Cad;
using JJ.JewelCad.AI;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain;
using Rhino;
using Rhino.Commands;
using Rhino.UI;
namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Only fixed typed adapters. Provider data cannot choose targets, grant approval or execute command strings.</summary>
internal static class NativeToolProposalExecutor
{
    internal static Result Review(RhinoDoc document, NativeToolProposal proposal, string expectedRevision, Guid[] capturedTargets, CadCommandContext proposalContext)
    {
        if(proposal.Tool==NativeProposalTool.ParameterEdit){RhinoApp.WriteLine("ParameterEdit requires a locally captured scoped modification plan. Use selected-design editing controls; generic proposal execution is forbidden.");return Result.Failure;}
        var commandContext = IntelligentCadCommandReview.Snapshot(proposalContext);
        var plugin = JJJewelCadPlugin.Instance;
        bool ContextValid() => RhinoDoc.ActiveDoc?.RuntimeSerialNumber == document.RuntimeSerialNumber &&
            plugin?.WorkspaceRevision(document) == expectedRevision &&
            capturedTargets.OrderBy(id => id).SequenceEqual(document.Objects.GetSelectedObjects(false, false).Select(o => o.Id).OrderBy(id => id));
        if (!ContextValid() || document.ModelUnitSystem != UnitSystem.Millimeters || proposal.Unknowns.Length != 0) return Result.Failure;
        // Capabilities are registered by this trusted adapter, never supplied by a provider.
        // HostAvailable means local review adapter present in this context, NOT runtime-verified geometry.
        var registered = new[] { NativeProposalTool.Ornament, NativeProposalTool.Bracelet, NativeProposalTool.Bangle,
            NativeProposalTool.Kada, NativeProposalTool.SolidText, NativeProposalTool.EngraveText, NativeProposalTool.EmbossText,
            NativeProposalTool.Nameplate, NativeProposalTool.Pattern, NativeProposalTool.Connector, NativeProposalTool.Material,
            NativeProposalTool.LibraryComponent, NativeProposalTool.OriginalMotif };
        var planner = new JewelleryOperationPlanner(registered.Select(tool => new JewelleryEngineCapability(tool,
            ContextValid(), "Existing typed tool parameters; native target/dimension validation follows.",
            "Local detached review or material review; no execution authority from routing.")));
        var route = planner.Review(new[] { new JewelleryPlannedOperation(Guid.NewGuid(), proposal.Tool,
            NativeToolProposal.Serialize(proposal), Array.Empty<Guid>()) }, true, CancellationToken.None);
        if (!route.CanEnterLocalReview) { RhinoApp.WriteLine(string.Join("; ", route.Errors)); return Result.Failure; }

        // Use the context captured before the provider/local proposal, not a freshly adopted baseline.
        var contextPreflight = IntelligentCadCommandReview.Review(proposal, commandContext, IntelligentCommandContext.Capture(document), true);
        if (!contextPreflight.CanReview) { RhinoApp.WriteLine(string.Join("; ", contextPreflight.Errors)); return Result.Failure; }

        using var review = new Dialog<bool> { Title = "JJ — typed AI tool proposal" };
        var layout = NativePatternConnectorTools.Layout();
        layout.AddRow(new Label { Text = "Provider proposal is DATA, not approval. Review every dimension/assumption. Targets are the locally captured selection only; no target IDs came from the provider.\nFinal native parameter/geometry/material review follows. Any edits there become a fresh human-reviewed recipe. No manufacturing certification." });
        layout.AddRow(new TextArea { Text = NativeToolProposal.Serialize(proposal), ReadOnly = true, Height = 320, Wrap = true });
        layout.AddRow(new TextArea { Text = "LOCAL CONTEXT ONLY — not uploaded. Confirm these targets/create-only intent.\n" + System.Text.Json.JsonSerializer.Serialize(commandContext), ReadOnly = true, Height = 130, Wrap = true });
        var targetsConfirmed = new CheckBox { Text = "I explicitly confirm these target IDs, or create-only intent for this proposal", Checked = false };
        layout.AddRow(targetsConfirmed);
        var assumptions = new CheckBox { Text = "I reviewed all parameters and every listed assumption", Checked = false };
        layout.AddRow(assumptions); var apply = new Button { Text = "Review actual host output", Enabled = false }; var cancel = new Button { Text = "Cancel" };
        assumptions.CheckedChanged += (_, _) => apply.Enabled = assumptions.Checked == true && targetsConfirmed.Checked == true;
        targetsConfirmed.CheckedChanged += (_, _) => apply.Enabled = assumptions.Checked == true && targetsConfirmed.Checked == true;
        apply.Click += (_, _) => review.Close(true); cancel.Click += (_, _) => review.Close(false); review.AbortButton = cancel;
        layout.AddRow(cancel, apply); review.Content = layout;
        if (!review.ShowModal(RhinoEtoApp.MainWindow)) return Result.Cancel;
        if (!ContextValid()) return Result.Failure;
        var freshReview = IntelligentCadCommandReview.Review(proposal, commandContext, IntelligentCommandContext.Capture(document), targetsConfirmed.Checked == true);
        if (!freshReview.CanReview) { RhinoApp.WriteLine(string.Join("; ", freshReview.Errors)); return Result.Failure; }
        try
        {
            var documentId = document.RuntimeSerialNumber.ToString(CultureInfo.InvariantCulture);
            var design = Guid.NewGuid().ToString("D"); var component = Guid.NewGuid().ToString("D");
            var approval = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            IpcEnvelope<RhinoToolRequest> Envelope(string operation, RhinoToolRequest payload) => new(Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"), operation, expectedRevision, DateTimeOffset.UtcNow.AddMinutes(2), payload);
            switch (proposal.Tool)
            {
                case NativeProposalTool.OriginalMotif:
                    return OriginalMotifHost.Review(document, proposal, expectedRevision, capturedTargets);
                case NativeProposalTool.LibraryComponent:
                {
                    var p = proposal.Read<SmartLibraryComponentProposal>();
                    var config = new SmartComponentConfiguration(1,Guid.NewGuid(),p.DefinitionId,p.DefinitionVersion,p.Values,p.Xmm,p.Ymm,p.Zmm,p.RotationDegrees,Array.Empty<Guid>());
                    return SmartComponentHost.Execute(document,config,expectedRevision);
                }
                case NativeProposalTool.Pattern: return NativePatternConnectorTools.Pattern(document, proposal.Read<NativePatternParameters>());
                case NativeProposalTool.Connector: return NativePatternConnectorTools.Connector(document, proposal.Read<ConnectorConfiguration>());
                case NativeProposalTool.Material: return NativeMaterialTool.Run(document, proposal.Read<NativeMaterialProposal>());
                case NativeProposalTool.Ornament:
                {
                    var p = proposal.Read<NativeOrnamentProposal>(); var parameters = NativeOrnamentCommandCompiler.Compile(p.Kind, p.Dimensions);
                    var request = new RhinoOrnamentRequest(RhinoOrnamentOperationKind.CreateOrnament, documentId, design, component, Guid.NewGuid().ToString("D"), approval, parameters);
                    var result = plugin!.ExecuteNativeOrnament(document, Envelope(RhinoIpcOperations.OrnamentOperationExecute, RhinoToolRequest.ForOrnament(request)), CancellationToken.None);
                    return result.Succeeded ? Result.Success : Result.Failure;
                }
                case NativeProposalTool.Bangle:
                case NativeProposalTool.Kada:
                case NativeProposalTool.Bracelet:
                {
                    RhinoWristwearRequest request;
                    if (proposal.Tool == NativeProposalTool.Bracelet)
                        request = new RhinoWristwearRequest(RhinoWristwearOperationKind.CreateWristwear, documentId, design, component, approval, NativeBraceletCommandCompiler.Compile(proposal.Read<NativeBraceletDimensions>()));
                    else
                    {
                        var p = proposal.Read<NativeBandProposal>();
                        request = NativeWristwearCommandCompiler.Compile(proposal.Tool == NativeProposalTool.Kada, p.InnerDiameterMm, p.WidthMm, p.ThicknessMm, p.OvalRatio, documentId, design, component, approval);
                    }
                    var result = plugin!.ExecuteNativeWristwear(document, Envelope(RhinoIpcOperations.WristwearOperationExecute, RhinoToolRequest.ForWristwear(request)), CancellationToken.None);
                    return result.Succeeded ? Result.Success : Result.Failure;
                }
                case NativeProposalTool.Nameplate:
                    return NativeTextTool.Run(document, false, nameplate: true, proposedPlate: proposal.Read<NativeNameplateProposal>());
                case NativeProposalTool.SolidText:
                case NativeProposalTool.EngraveText:
                case NativeProposalTool.EmbossText:
                    return NativeTextTool.Run(document, proposal.Tool == NativeProposalTool.EngraveText,
                        emboss: proposal.Tool == NativeProposalTool.EmbossText, proposed: proposal.Read<NativeTextProposal>());
                default: throw new ArgumentException("Unavailable typed tool.");
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        { RhinoApp.WriteLine("Typed proposal refused: " + ex.Message); return Result.Failure; }
    }
}
