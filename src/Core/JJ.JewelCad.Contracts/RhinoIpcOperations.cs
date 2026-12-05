namespace JJ.JewelCad.Contracts;

/// <summary>Closed operation identifiers understood by the Rhino plugin. No command/script pass-through exists.</summary>
public static class RhinoIpcOperations
{
    public const string DocumentSnapshotGet = "document.snapshot.get";
    public const string DocumentList = "document.list";
    public const string GeometryOperationExecute = "geometry.operation.execute";
    public const string JewelleryOperationExecute = "jewellery.operation.execute";
    public const int JewelleryOperationsMinimumMinorVersion = 2;
    public const string RingDesignOperationExecute = "ringdesign.operation.execute";
    public const int RingDesignOperationsMinimumMinorVersion = 3;
    public const string GemstoneOperationExecute = "gemstone.operation.execute";
    public const int GemstoneOperationsMinimumMinorVersion = 4;
    public const string SettingOperationExecute = "setting.operation.execute";
    public const int SettingOperationsMinimumMinorVersion = 5;
    public const string OrnamentOperationExecute = "ornament.operation.execute";
    public const int OrnamentOperationsMinimumMinorVersion = 6;
    public const string WristwearOperationExecute = "wristwear.operation.execute";
    public const int WristwearOperationsMinimumMinorVersion = 7;
    public const string SurfaceOperationExecute = "surface.operation.execute";
    public const int SurfaceOperationsMinimumMinorVersion = 8;
    public const string ComponentOperationExecute = "component.operation.execute";
    public const int ComponentOperationsMinimumMinorVersion = 9;
    public const string TextOperationExecute = "text.operation.execute";
    public const int TextOperationsMinimumMinorVersion = 10;
    public const string ValidationOperationExecute = "validation.operation.execute";
    public const int ValidationOperationsMinimumMinorVersion = 11;
    public const string MeasurementOperationExecute = "measurement.operation.execute";
    public const int MeasurementOperationsMinimumMinorVersion = 12;

    /// <summary>
    /// Projects a drawing view from live geometry. Minor 13, not folded into 12: a plugin built against minor 12 does not
    /// know this operation, and claiming it does would let a new desktop talk to an old plugin and get a silent
    /// "unsupported" for a view the user believes was drawn.
    /// </summary>
    public const string ViewOperationExecute = "view.operation.execute";
    public const int ViewOperationsMinimumMinorVersion = 13;

    /// <summary>
    /// Reads and applies material appearances on live geometry. Minor 14, not folded into 13: a minor-13 plugin has no material
    /// service and would answer "unsupported" for a request the caller believes is a material change.
    /// </summary>
    public const string MaterialOperationExecute = "material.operation.execute";
    public const int MaterialOperationsMinimumMinorVersion = 14;

    /// <summary>
    /// Poses, resets and captures animation frames on live geometry. Minor 15, not folded into 14: a minor-14 plugin has no
    /// animation service and would answer "unsupported" for a request the caller believes is a frame it can see.
    /// </summary>
    public const string AnimationOperationExecute = "animation.operation.execute";
    public const int AnimationOperationsMinimumMinorVersion = 15;

    /// <summary>
    /// Applies studio lighting and captures the viewport. Minor 16, not folded into 15: a minor-15 plugin has no render scene service and
    /// would answer "unsupported" for a request the caller believes is a picture it can open.
    /// </summary>
    public const string RenderOperationExecute = "render.operation.execute";
    public const int RenderOperationsMinimumMinorVersion = 16;

    /// <summary>
    /// Writes CAD files, validates meshes and builds production packages. Minor 17, not folded into 16: a minor-16 plugin has no export
    /// service and would answer "unsupported" for a request the caller believes is a STEP file on disk.
    /// </summary>
    public const string ExportOperationExecute = "export.operation.execute";
    public const int ExportOperationsMinimumMinorVersion = 17;
    public const string ObjectsList = "objects.list";
    public const string ObjectInspect = "object.inspect";
    public const string SelectionGet = "selection.get";
    public const string SelectionSet = "selection.set";
    public const string DocumentChangesGet = "document.changes.get";
}
