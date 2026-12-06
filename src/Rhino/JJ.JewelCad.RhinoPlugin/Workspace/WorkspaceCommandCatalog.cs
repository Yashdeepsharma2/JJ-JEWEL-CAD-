namespace JJ.JewelCad.RhinoPlugin.Workspace;

/// <summary>Only reviewed typed host actions may be invoked. Never accept command text from AI or a search box.</summary>
internal enum WorkspaceAction { Redraw, ZoomExtents, Deselect }
internal sealed record WorkspaceCommand(string Category, string Name, WorkspaceAction? Action, string Availability);
internal static class WorkspaceCommandCatalog
{
    internal static readonly IReadOnlyList<WorkspaceCommand> Items = Array.AsReadOnly(new[]
    {
        new WorkspaceCommand("File and Project", "Save document…", null, "Unavailable here: use Rhino File > Save and verify destination."),
        new WorkspaceCommand("Ring Design", "Create ring", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Shank Design", "Edit shank", null, "Unavailable: revision-bound parameter editor pending."),
        new WorkspaceCommand("Gemstone", "Gemstone catalogue", null, "Unavailable: host panel catalogue adapter pending."),
        new WorkspaceCommand("Gemstone Setting", "Create setting", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Prongs and Bezels", "Edit prongs / bezel", null, "Unavailable: integrated typed parameter editor pending."),
        new WorkspaceCommand("Earrings", "Earring tools", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Pendants", "Pendant tools", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Necklace and Bracelet", "Necklace / bracelet tools", null, "Unavailable: integrated typed review/approval adapter pending."),
        new WorkspaceCommand("Surface and Solid Modelling", "Object properties", null, "Unavailable here: use native Rhino Properties panel."),
        new WorkspaceCommand("Text and Engraving", "Text / engraving tools", null, "Unavailable: integrated typed text editor pending."),
        new WorkspaceCommand("Pattern and Repetition", "Pattern tools", null, "Unavailable: reviewed pattern adapter pending."),
        new WorkspaceCommand("Materials and Rendering", "Material tools", null, "Unavailable: integrated material assignment adapter pending."),
        new WorkspaceCommand("Measurements and Manufacturing", "Manufacturing check", null, "Unavailable: integrated validation result panel pending."),
        new WorkspaceCommand("CAD Export", "Validated export", null, "Unavailable: validation and approval adapter pending."),
        new WorkspaceCommand("Workspace", "Refresh viewport", WorkspaceAction.Redraw, "Redraw the actual Rhino views."),
        new WorkspaceCommand("Workspace", "Clear selection", WorkspaceAction.Deselect, "Deselect objects in the actual document."),
        new WorkspaceCommand("Workspace", "Zoom extents", WorkspaceAction.ZoomExtents, "Native Rhino viewport API."),
        new WorkspaceCommand("Workspace", "Layers", null, "Unavailable here: use native Rhino Layers panel."),
        new WorkspaceCommand("Workspace", "Undo", null, "Use Rhino Undo; panel undo adapter is not implemented."),
        new WorkspaceCommand("Workspace", "Redo", null, "Use Rhino Redo; panel undo adapter is not implemented.")
    });
}
