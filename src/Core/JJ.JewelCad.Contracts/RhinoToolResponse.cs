namespace JJ.JewelCad.Contracts;

/// <summary>Operation result union. Every collection is bounded by the operation that produced it.</summary>
public sealed class RhinoToolResponse
{
    public RhinoToolResponse(
        string? documentId,
        string? documentName,
        string? documentRevision,
        string? fileName,
        DateTimeOffset? modifiedAt,
        string? createdObjectId = null,
        string? rhinoVersion = null,
        RhinoDocumentSnapshot? snapshot = null,
        RhinoDocumentSnapshot[]? documents = null,
        RhinoObjectSummary[]? objects = null,
        string[]? selectedObjectIds = null,
        RhinoChangeFeed? changeFeed = null,
        RhinoJewelleryResult? jewelleryResult = null,
        RhinoRingDesignResult? ringDesignResult = null,
        RhinoGemstoneResult? gemstoneResult = null,
        RhinoSettingResult? settingResult = null,
        RhinoOrnamentResult? ornamentResult = null,
        RhinoWristwearResult? wristwearResult = null,
        RhinoSurfaceResult? surfaceResult = null,
        RhinoComponentResult? componentResult = null,
        RhinoTextResult? textResult = null,
        RhinoValidationResult? validationResult = null,
        RhinoMeasurementResult? measurementResult = null,
        RhinoViewResult? viewResult = null,
        RhinoMaterialResult? materialResult = null,
        RhinoAnimationResult? animationResult = null,
        RhinoRenderResult? renderResult = null,
        RhinoExportResult? exportResult = null)
    {
        DocumentId = documentId;
        DocumentName = documentName;
        DocumentRevision = documentRevision;
        FileName = fileName;
        ModifiedAt = modifiedAt;
        CreatedObjectId = createdObjectId;
        RhinoVersion = rhinoVersion;
        Snapshot = snapshot;
        Documents = documents is null ? Array.Empty<RhinoDocumentSnapshot>() : (RhinoDocumentSnapshot[])documents.Clone();
        Objects = objects is null ? Array.Empty<RhinoObjectSummary>() : (RhinoObjectSummary[])objects.Clone();
        SelectedObjectIds = selectedObjectIds is null ? Array.Empty<string>() : (string[])selectedObjectIds.Clone();
        ChangeFeed = changeFeed;
        JewelleryResult = jewelleryResult;
        RingDesignResult = ringDesignResult;
        GemstoneResult = gemstoneResult;
        SettingResult = settingResult;
        OrnamentResult = ornamentResult;
        WristwearResult = wristwearResult;
        SurfaceResult = surfaceResult;
        ComponentResult = componentResult;
        TextResult = textResult;
        ValidationResult = validationResult;
        MeasurementResult = measurementResult;
        ViewResult = viewResult;
        MaterialResult = materialResult;
        AnimationResult = animationResult;
        RenderResult = renderResult;
        ExportResult = exportResult;
    }

    public string? DocumentId { get; }
    public string? DocumentName { get; }
    public string? DocumentRevision { get; }
    public string? FileName { get; }
    public DateTimeOffset? ModifiedAt { get; }
    public string? CreatedObjectId { get; }
    public string? RhinoVersion { get; }
    public RhinoDocumentSnapshot? Snapshot { get; }
    public RhinoDocumentSnapshot[] Documents { get; }
    public RhinoObjectSummary[] Objects { get; }
    public string[] SelectedObjectIds { get; }
    public RhinoChangeFeed? ChangeFeed { get; }
    public RhinoJewelleryResult? JewelleryResult { get; }
    public RhinoRingDesignResult? RingDesignResult { get; }
    public RhinoGemstoneResult? GemstoneResult { get; }
    public RhinoSettingResult? SettingResult { get; }
    public RhinoOrnamentResult? OrnamentResult { get; }
    public RhinoWristwearResult? WristwearResult { get; }
    public RhinoSurfaceResult? SurfaceResult { get; }

    /// <summary>The component-library result, when the operation was <c>component.operation.execute</c>.</summary>
    public RhinoComponentResult? ComponentResult { get; }

    /// <summary>The text result, when the operation was <c>text.operation.execute</c>.</summary>
    public RhinoTextResult? TextResult { get; }

    /// <summary>The manufacturing-validation result, when the operation was a validation run.</summary>
    public RhinoValidationResult? ValidationResult { get; }

    /// <summary>The measurements produced by a measurement request.</summary>
    public RhinoMeasurementResult? MeasurementResult { get; }

    /// <summary>The projected view, when the request was a view operation.</summary>
    public RhinoViewResult? ViewResult { get; }

    /// <summary>What the document holds after a material operation.</summary>
    public RhinoMaterialResult? MaterialResult { get; }

    /// <summary>
    /// What an animation operation did: which objects it moved, which it refused, and where a captured frame was written.
    ///
    /// Present only for an animation request. A caller that gets null here and asked for an animation should treat that as a
    /// failure, not as an animation that applied to nothing.
    /// </summary>
    public RhinoAnimationResult? AnimationResult { get; }

    /// <summary>
    /// What a rendering operation did: which lights it created, which file it wrote, and where the image landed.
    ///
    /// Present only for a rendering request. A caller that gets null here and asked for a render should treat that as a failure, not as a
    /// render that produced no image by choice.
    /// </summary>
    public RhinoRenderResult? RenderResult { get; }
    public RhinoExportResult? ExportResult { get; }
}
