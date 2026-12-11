namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Only reviewed typed host actions may be invoked. Never accept command text from AI or a search box.</summary>
internal enum WorkspaceAction
{
    Redraw, ZoomExtents, Deselect, OpenFileWorkspace, OpenProperties, OpenSettings,
    OpenComponents, OpenPatterns, OpenRendering, OpenManufacturing, OpenLayers, OpenHistory, OpenSurface
}
internal sealed record WorkspaceCommand(string Category, string Name, WorkspaceAction? Action, string Availability);
internal static class WorkspaceCommandCatalog
{
    internal static readonly IReadOnlyList<WorkspaceCommand> Items = Array.AsReadOnly(new[]
    {
        new WorkspaceCommand("File and Project", "Open CAD file workspace…", WorkspaceAction.OpenFileWorkspace, "Open registered archive inspection/export controls. Does not save automatically."),
        new WorkspaceCommand("Ring Design", "Create ring", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Shank Design", "Edit shank", null, "Unavailable: revision-bound parameter editor pending."),
        new WorkspaceCommand("Gemstone", "Gemstone catalogue", null, "Unavailable: host panel catalogue adapter pending."),
        new WorkspaceCommand("Gemstone Setting", "Open managed-stone setting review…", WorkspaceAction.OpenSettings, "Open existing constrained prong/bezel review. Not automatic channel/pavé creation."),
        new WorkspaceCommand("Prongs and Bezels", "Open setting parameter review…", WorkspaceAction.OpenSettings, "Open existing setting editor with selection/revision and geometry-review boundaries."),
        new WorkspaceCommand("Earrings", "Earring tools", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Pendants", "Pendant tools", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Necklace and Bracelet", "Necklace / bracelet tools", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Surface and Solid Modelling", "Open jewellery properties…", WorkspaceAction.OpenProperties, "Open registered properties panel; edits retain their own preflight and approval."),
        new WorkspaceCommand("Text and Engraving", "Text / engraving tools", null, "Unavailable: integrated typed text editor pending."),
        new WorkspaceCommand("Pattern and Repetition", "Open pattern designer…", WorkspaceAction.OpenPatterns, "Open bounded pattern controls; no copies are created by opening the panel."),
        new WorkspaceCommand("Materials and Rendering", "Open rendering and material review…", WorkspaceAction.OpenRendering, "Open registered rendering controls; no automatic assignment or render."),
        new WorkspaceCommand("Measurements and Manufacturing", "Open manufacturing preparation…", WorkspaceAction.OpenManufacturing, "Open inspection controls, not a manufacturing-readiness certificate."),
        new WorkspaceCommand("Library", "Open smart component library…", WorkspaceAction.OpenComponents, "Open registered component browsing/review; does not insert geometry automatically."),
        new WorkspaceCommand("CAD Export", "Validated export", null, "Unavailable: validation and approval adapter pending."),
        new WorkspaceCommand("Workspace", "Refresh viewport", WorkspaceAction.Redraw, "Redraw the actual Rhino views."),
        new WorkspaceCommand("Workspace", "Clear selection", WorkspaceAction.Deselect, "Deselect objects in the actual document."),
        new WorkspaceCommand("Workspace", "Zoom extents", WorkspaceAction.ZoomExtents, "Native Rhino viewport API."),
        new WorkspaceCommand("Workspace", "Open viewport and layers…", WorkspaceAction.OpenLayers, "Open actual document layer/view controls; state edits keep their own checks."),
        new WorkspaceCommand("Workspace", "Review native Undo / Redo…", WorkspaceAction.OpenHistory, "Open existing native history review; does not execute Undo or Redo automatically."),
        new WorkspaceCommand("Surface and Solid Modelling", "Open surface workshop…", WorkspaceAction.OpenSurface, "Open registered typed surface controls; native geometry qualification remains required.")
    });
}
