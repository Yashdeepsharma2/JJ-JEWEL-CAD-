using System.Collections.ObjectModel;
using JJ.JewelCad.Contracts;
using Rhino;

namespace JJ.JewelCad.RhinoPlugin;

internal delegate IpcResponse<RhinoToolResponse> RhinoCommandHandler(
    RhinoIpcDispatcher dispatcher,
    IpcEnvelope<RhinoToolRequest> request,
    RhinoDoc? document,
    CancellationToken cancellationToken);

internal sealed class RhinoCommandDefinition
{
    public RhinoCommandDefinition(string operation, bool requiresDocument, bool allowActiveDocument, bool requiresApproval, RhinoCommandHandler handler)
    {
        Operation = operation;
        RequiresDocument = requiresDocument;
        AllowActiveDocument = allowActiveDocument;
        RequiresApproval = requiresApproval;
        Handler = handler;
    }

    public string Operation { get; }
    public bool RequiresDocument { get; }
    public bool AllowActiveDocument { get; }
    public bool RequiresApproval { get; }
    public RhinoCommandHandler Handler { get; }
}

/// <summary>Explicit registration table. No request text is forwarded to Rhino command/script execution.</summary>
internal sealed class RhinoCommandRegistry
{
    private readonly IReadOnlyDictionary<string, RhinoCommandDefinition> _commands;

    public RhinoCommandRegistry()
    {
        var commands = new Dictionary<string, RhinoCommandDefinition>(StringComparer.Ordinal)
        {
            [RhinoIpcOperations.DocumentSnapshotGet] = new(
                RhinoIpcOperations.DocumentSnapshotGet, requiresDocument: true, allowActiveDocument: true, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.GetDocumentSnapshot(request, document)),
            [RhinoIpcOperations.DocumentList] = new(
                RhinoIpcOperations.DocumentList, requiresDocument: false, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.GetOpenDocuments(request)),
            [RhinoIpcOperations.GeometryOperationExecute] = new(
                RhinoIpcOperations.GeometryOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: true,
                static (dispatcher, request, document, token) => dispatcher.ExecuteGeometry(request, document!, token)),
            [RhinoIpcOperations.JewelleryOperationExecute] = new(
                RhinoIpcOperations.JewelleryOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteJewellery(request, document!, token)),
            [RhinoIpcOperations.RingDesignOperationExecute] = new(
                RhinoIpcOperations.RingDesignOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteRingDesign(request, document!, token)),
            [RhinoIpcOperations.GemstoneOperationExecute] = new(
                RhinoIpcOperations.GemstoneOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteGemstone(request, document!, token)),
            [RhinoIpcOperations.SettingOperationExecute] = new(
                RhinoIpcOperations.SettingOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteSetting(request, document!, token)),
            [RhinoIpcOperations.OrnamentOperationExecute] = new(
                RhinoIpcOperations.OrnamentOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteOrnament(request, document!, token)),

            [RhinoIpcOperations.WristwearOperationExecute] = new(
                RhinoIpcOperations.WristwearOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteWristwear(request, document!, token)),

            [RhinoIpcOperations.SurfaceOperationExecute] = new(
                RhinoIpcOperations.SurfaceOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteSurface(request, document!, token)),

            [RhinoIpcOperations.ComponentOperationExecute] = new(
                RhinoIpcOperations.ComponentOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteComponent(request, document!, token)),

            // Text operations require the user's approval only when they change existing geometry (engrave, emboss,
            // regenerate), which is decided per request inside the dispatcher rather than by the command entry - a single
            // entry cannot express "approval depends on which of six operations was asked for".
            [RhinoIpcOperations.TextOperationExecute] = new(
                RhinoIpcOperations.TextOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteText(request, document!, token)),

            // Validation is a read-only inspection: it requires a document but never an approval, because it cannot change
            // anything. An empty selection is answered with a result that says so rather than an error.
            [RhinoIpcOperations.ValidationOperationExecute] = new(
                RhinoIpcOperations.ValidationOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteValidation(request, document!, token)),

            // Measurement is a read: it needs a document and never an approval, because measuring geometry cannot change it.
            [RhinoIpcOperations.MeasurementOperationExecute] = new(
                RhinoIpcOperations.MeasurementOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteMeasurement(request, document!, token)),

            // A view is a read like measurement: it needs a document, never an approval, and cannot change geometry.
            [RhinoIpcOperations.ViewOperationExecute] = new(
                RhinoIpcOperations.ViewOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteView(request, document!, token)),

            // A material change alters appearance, never geometry. It requires a document, and no plan approval: the object a
            // workshop cuts is untouched by a colour.
            [RhinoIpcOperations.MaterialOperationExecute] = new(
                RhinoIpcOperations.MaterialOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteMaterial(request, document!, token)),

            // An animation frame moves objects and is undoable as one step. It requires a document because a frame is applied to
            // specific objects, and it requires no plan approval: nothing is manufactured by a preview.
            [RhinoIpcOperations.AnimationOperationExecute] = new(
                RhinoIpcOperations.AnimationOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteAnimation(request, document!, token)),

            // Applying a scene adds lights and changes the ground plane, so it requires a document and is undoable. Capturing changes
            // nothing and writes a file, which no approval gate governs: nothing is manufactured by a picture.
            [RhinoIpcOperations.RenderOperationExecute] = new(
                RhinoIpcOperations.RenderOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ExecuteRender(request, document!, token)),

            // Export writes files. It requires a document because it needs geometry and a unit system to write them from, and it sits
            // behind the approval gate: a file that goes to a casting house is a manufacturing act, not a preview.
            [RhinoIpcOperations.ExportOperationExecute] = new(
                RhinoIpcOperations.ExportOperationExecute, requiresDocument: true, allowActiveDocument: false, requiresApproval: true,
                static (dispatcher, request, document, token) => dispatcher.ExecuteExport(request, document!, token)),

            [RhinoIpcOperations.ObjectsList] = new(
                RhinoIpcOperations.ObjectsList, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.ListObjects(request, document!)),
            [RhinoIpcOperations.ObjectInspect] = new(
                RhinoIpcOperations.ObjectInspect, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.InspectObject(request, document!)),
            [RhinoIpcOperations.SelectionGet] = new(
                RhinoIpcOperations.SelectionGet, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.GetSelection(request, document!)),
            [RhinoIpcOperations.SelectionSet] = new(
                RhinoIpcOperations.SelectionSet, requiresDocument: true, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.SetSelection(request, document!)),
            [RhinoIpcOperations.DocumentChangesGet] = new(
                RhinoIpcOperations.DocumentChangesGet, requiresDocument: false, allowActiveDocument: false, requiresApproval: false,
                static (dispatcher, request, document, token) => dispatcher.GetChanges(request))
        };
        _commands = new ReadOnlyDictionary<string, RhinoCommandDefinition>(commands);
    }

    public bool TryGet(string operation, out RhinoCommandDefinition definition) => _commands.TryGetValue(operation, out definition!);
}
