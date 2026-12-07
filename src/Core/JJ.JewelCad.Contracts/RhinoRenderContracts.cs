namespace JJ.JewelCad.Contracts;

/// <summary>What a rendering request asks the host to do.</summary>
public enum RhinoRenderOperationKind
{
    /// <summary>Report what this host can do, so the desktop disables what it cannot.</summary>
    Capabilities = 0,

    /// <summary>Apply a scene's lights, ground plane and environment to the document.</summary>
    ApplyScene = 1,

    /// <summary>Remove the scene's lights and restore the ground plane.</summary>
    ResetScene = 2,

    /// <summary>Capture the active viewport and write one image.</summary>
    CaptureImage = 3,

    /// <summary>Apply a scene and capture it in one request, which is what a queued render does.</summary>
    ApplyAndCapture = 4
}

/// <summary>
/// One studio light, described in the flat terms a wire can carry.
///
/// <para>Mirrors the domain's <c>StudioLightDefinition</c> rather than embedding it: the domain type validates on construction and a
/// deserialiser cannot run that validation, so the contract carries the numbers and the host builds the domain type, which then refuses a
/// bad value at the point it is used.</para>
/// </summary>
public sealed record RhinoStudioLight
{
    public const double MinimumElevation = -89d;
    public const double MaximumElevation = 89d;

    public string Id { get; }

    /// <summary>"Softbox", "Strip", "AreaLight", "Directional", "Point" or "Spot".</summary>
    public string Kind { get; }

    /// <summary>"Key", "Fill", "Rim", "Sparkle", "Background" or "Ambient".</summary>
    public string Purpose { get; }

    public string Name { get; }
    public double Intensity { get; }
    public int ColourRed { get; }
    public int ColourGreen { get; }
    public int ColourBlue { get; }
    public double AzimuthDegrees { get; }
    public double ElevationDegrees { get; }
    public double DistanceMultiplier { get; }
    public double SizeMultiplier { get; }
    public bool CastsShadow { get; }
    public double ShadowIntensity { get; }

    public RhinoStudioLight(
        string id,
        string kind,
        string purpose,
        string name,
        double intensity,
        int colourRed = 255,
        int colourGreen = 255,
        int colourBlue = 255,
        double azimuthDegrees = 35d,
        double elevationDegrees = 40d,
        double distanceMultiplier = 2d,
        double sizeMultiplier = 0.8d,
        bool castsShadow = true,
        double shadowIntensity = 0.5d)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new ArgumentException("A light needs an id.", nameof(id));

        if ((kind is null || string.IsNullOrWhiteSpace(kind)))
            throw new ArgumentException("A light needs a kind.", nameof(kind));

        Id = id.Trim();
        Kind = kind.Trim();
        Purpose = (purpose is null || string.IsNullOrWhiteSpace(purpose)) ? "Key" : purpose.Trim();
        Name = (name is null || string.IsNullOrWhiteSpace(name)) ? Id : name.Trim();

        ValidateRange(intensity, 0d, 100d, nameof(intensity));
        Intensity = intensity;

        if (colourRed < 0 || colourRed > 255) throw new ArgumentOutOfRangeException(nameof(colourRed));
        if (colourGreen < 0 || colourGreen > 255) throw new ArgumentOutOfRangeException(nameof(colourGreen));
        if (colourBlue < 0 || colourBlue > 255) throw new ArgumentOutOfRangeException(nameof(colourBlue));

        ColourRed = colourRed;
        ColourGreen = colourGreen;
        ColourBlue = colourBlue;

        if (double.IsNaN(elevationDegrees) || elevationDegrees <= MinimumElevation || elevationDegrees >= MaximumElevation)
            throw new ArgumentOutOfRangeException(nameof(elevationDegrees),
                $"A light's elevation must be within ({MinimumElevation}, {MaximumElevation}) degrees.");

        AzimuthDegrees = azimuthDegrees;
        ElevationDegrees = elevationDegrees;

        ValidateRange(distanceMultiplier, 0.1d, 50d, nameof(distanceMultiplier));
        DistanceMultiplier = distanceMultiplier;

        ValidateRange(sizeMultiplier, 0.001d, 20d, nameof(sizeMultiplier));
        SizeMultiplier = sizeMultiplier;

        ValidateRange(shadowIntensity, 0d, 1d, nameof(shadowIntensity));

        CastsShadow = castsShadow;
        ShadowIntensity = shadowIntensity;
    }

    private static void ValidateRange(double value, double minimum, double maximum, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < minimum || value > maximum)
            throw new ArgumentOutOfRangeException(name, $"A value must be within [{minimum}, {maximum}].");
    }
}

/// <summary>
/// A rendering request to the host.
/// </summary>
public sealed record RhinoRenderRequest
{
    public const int MaximumLights = 24;

    public RhinoRenderOperationKind Operation { get; }
    public string? DocumentId { get; }
    public IReadOnlyList<RhinoStudioLight> Lights { get; }

    /// <summary>The piece's bounding radius in millimetres, which every light's distance is a multiple of.</summary>
    public double PieceRadiusMm { get; }
    public double PieceCentreX { get; }
    public double PieceCentreY { get; }
    public double PieceCentreZ { get; }

    /// <summary>Whether the host should enable the ground plane for this scene.</summary>
    public bool GroundPlaneEnabled { get; }

    /// <summary>Whether the ground plane catches shadow only, so the piece appears to float on a shadow with no visible floor.</summary>
    public bool GroundPlaneShadowOnly { get; }

    /// <summary>The ground plane's absolute altitude in the document.</summary>
    public double GroundPlaneAltitude { get; }

    public bool SkylightEnabled { get; }

    // ---- output, for a capture
    public int WidthPixels { get; }
    public int HeightPixels { get; }

    /// <summary>"Png", "Jpeg", "Tiff" or "Bmp".</summary>
    public string Format { get; }
    public int JpegQuality { get; }
    public bool TransparentBackground { get; }
    public string? OutputPath { get; }

    /// <summary>A name recorded on the undo record, so a user finds the change in Rhino's undo list.</summary>
    public string? SceneName { get; }

    public RhinoRenderRequest(
        RhinoRenderOperationKind operation,
        string? documentId = null,
        IReadOnlyList<RhinoStudioLight>? lights = null,
        double pieceRadiusMm = 10d,
        double pieceCentreX = 0d,
        double pieceCentreY = 0d,
        double pieceCentreZ = 0d,
        bool groundPlaneEnabled = true,
        bool groundPlaneShadowOnly = false,
        double groundPlaneAltitude = 0d,
        bool skylightEnabled = true,
        int widthPixels = 1920,
        int heightPixels = 1080,
        string format = "Png",
        int jpegQuality = 92,
        bool transparentBackground = false,
        string? outputPath = null,
        string? sceneName = null)
    {
        if (!Enum.IsDefined(typeof(RhinoRenderOperationKind), operation))
            throw new ArgumentException("The render operation is unsupported.", nameof(operation));

        Operation = operation;
        DocumentId = (documentId is null || string.IsNullOrWhiteSpace(documentId)) ? null : documentId.Trim();

        var cleanLights = lights ?? Array.Empty<RhinoStudioLight>();
        if (cleanLights.Count > MaximumLights)
            throw new ArgumentException($"A render request carries at most {MaximumLights} lights.", nameof(lights));

        var duplicate = cleanLights.GroupBy(light => light.Id, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException($"Two lights share the id '{duplicate.Key}'.", nameof(lights));

        Lights = cleanLights;

        if (pieceRadiusMm <= 0d || double.IsNaN(pieceRadiusMm))
            throw new ArgumentOutOfRangeException(nameof(pieceRadiusMm), "The piece must have a radius greater than zero.");

        PieceRadiusMm = pieceRadiusMm;
        PieceCentreX = pieceCentreX;
        PieceCentreY = pieceCentreY;
        PieceCentreZ = pieceCentreZ;

        GroundPlaneEnabled = groundPlaneEnabled;
        GroundPlaneShadowOnly = groundPlaneShadowOnly;
        GroundPlaneAltitude = groundPlaneAltitude;
        SkylightEnabled = skylightEnabled;

        if (widthPixels < 16 || widthPixels > 16384)
            throw new ArgumentOutOfRangeException(nameof(widthPixels), "A width must be within [16, 16384] pixels.");
        if (heightPixels < 16 || heightPixels > 16384)
            throw new ArgumentOutOfRangeException(nameof(heightPixels), "A height must be within [16, 16384] pixels.");

        WidthPixels = widthPixels;
        HeightPixels = heightPixels;
        Format = (format is null || string.IsNullOrWhiteSpace(format)) ? "Png" : format.Trim();
        JpegQuality = jpegQuality < 1 ? 1 : (jpegQuality > 100 ? 100 : jpegQuality);
        TransparentBackground = transparentBackground;
        OutputPath = (outputPath is null || string.IsNullOrWhiteSpace(outputPath)) ? null : outputPath.Trim();
        SceneName = (sceneName is null || string.IsNullOrWhiteSpace(sceneName)) ? null : sceneName.Trim();

        Validate();
    }

    public bool RequiresDocument => Operation != RhinoRenderOperationKind.Capabilities;

    public bool NeedsOutput =>
        Operation is RhinoRenderOperationKind.CaptureImage or RhinoRenderOperationKind.ApplyAndCapture;

    private void Validate()
    {
        if (RequiresDocument && DocumentId is null)
            throw new ArgumentException(
                "This rendering operation needs a document id. Without one the host cannot know which document to act on.",
                nameof(DocumentId));

        switch (Operation)
        {
            case RhinoRenderOperationKind.ApplyScene:
            case RhinoRenderOperationKind.ApplyAndCapture:
                if (Lights.Count == 0)
                    throw new ArgumentException(
                        "Applying a scene needs at least one light. A scene with no lights would render the piece black.",
                        nameof(Lights));
                break;

            case RhinoRenderOperationKind.Capabilities:
                if (Lights.Count > 0)
                    throw new ArgumentException("A capabilities request carries no lights.", nameof(Lights));
                break;
        }

        if (NeedsOutput && OutputPath is null)
            throw new ArgumentException(
                "A capture request needs an output path. Without one the image is captured and thrown away.",
                nameof(OutputPath));

        if (TransparentBackground && !string.Equals(Format, "Png", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(
                $"A {Format} cannot carry a transparent background. Use PNG for an alpha export.",
                nameof(TransparentBackground));
    }
}

/// <summary>What a host reports about rendering.</summary>
public sealed record RhinoRenderCapabilities
{
    public bool CanCaptureViewport { get; }
    public string? CaptureUnavailableReason { get; }
    public bool CanCreateLights { get; }
    public bool CanSetGroundPlane { get; }
    public bool CanCaptureTransparent { get; }
    public IReadOnlyList<string> SupportedFormats { get; }

    /// <summary>
    /// Whether a capture has actually succeeded in this session.
    ///
    /// Distinct from <see cref="CanCaptureViewport"/>, which says the host believes it can. This says it has. A desktop that shows an export
    /// button before anything has been proven is making a claim it has not earned; one that enables export after the first success is
    /// reporting evidence.
    /// </summary>
    public bool VerifiedInThisSession { get; }

    /// <summary>The appearance-claim refusal, carried on the response so no screen can show a render without it.</summary>
    public string? Disclaimer { get; }

    public RhinoRenderCapabilities(
        bool canCaptureViewport,
        string? captureUnavailableReason = null,
        bool canCreateLights = false,
        bool canSetGroundPlane = false,
        bool canCaptureTransparent = false,
        IReadOnlyList<string>? supportedFormats = null,
        bool verifiedInThisSession = false,
        string? disclaimer = null)
    {
        CanCaptureViewport = canCaptureViewport;
        CaptureUnavailableReason = (captureUnavailableReason is null || string.IsNullOrWhiteSpace(captureUnavailableReason)) ? null : captureUnavailableReason.Trim();
        CanCreateLights = canCreateLights;
        CanSetGroundPlane = canSetGroundPlane;
        CanCaptureTransparent = canCaptureTransparent;
        SupportedFormats = supportedFormats ?? Array.Empty<string>();
        VerifiedInThisSession = verifiedInThisSession;
        Disclaimer = (disclaimer is null || string.IsNullOrWhiteSpace(disclaimer)) ? null : disclaimer.Trim();
    }

    /// <summary>Everything unavailable, with the reason. A host that has not verified its capture path uses this.</summary>
    public static RhinoRenderCapabilities Unverified(string reason) => new(false, reason);
}

/// <summary>The result of a rendering operation.</summary>
public sealed record RhinoRenderResult
{
    public RhinoRenderOperationKind Operation { get; }
    public string DocumentId { get; }
    public RhinoRenderCapabilities? Capabilities { get; }

    /// <summary>The light ids the host created, so the desktop can remove exactly those later.</summary>
    public IReadOnlyList<string> CreatedLightIds { get; }

    /// <summary>The file written, set only when a capture succeeded and the file exists.</summary>
    public string? ImagePath { get; }

    /// <summary>The image's dimensions as read back from the written file, not as requested.</summary>
    public int ImageWidth { get; }
    public int ImageHeight { get; }

    /// <summary>The file's size on disk in bytes, read back after writing.</summary>
    public long ImageByteCount { get; }

    public IReadOnlyList<string> Warnings { get; }
    public IReadOnlyList<string> Refusals { get; }
    public string? UndoRecordName { get; }

    /// <summary>Whether the operation did everything asked.</summary>
    public bool IsComplete => Refusals.Count == 0;

    /// <summary>Whether an image was produced and verified on disk.</summary>
    public bool ProducedImage => ImagePath is not null && ImageByteCount > 0;

    public RhinoRenderResult(
        RhinoRenderOperationKind operation,
        string documentId,
        RhinoRenderCapabilities? capabilities = null,
        IReadOnlyList<string>? createdLightIds = null,
        string? imagePath = null,
        int imageWidth = 0,
        int imageHeight = 0,
        long imageByteCount = 0,
        IReadOnlyList<string>? warnings = null,
        IReadOnlyList<string>? refusals = null,
        string? undoRecordName = null)
    {
        Operation = operation;
        DocumentId = documentId ?? string.Empty;
        Capabilities = capabilities;
        CreatedLightIds = createdLightIds ?? Array.Empty<string>();
        ImagePath = (imagePath is null || string.IsNullOrWhiteSpace(imagePath)) ? null : imagePath.Trim();
        ImageWidth = imageWidth;
        ImageHeight = imageHeight;
        ImageByteCount = imageByteCount;
        Warnings = warnings ?? Array.Empty<string>();
        Refusals = refusals ?? Array.Empty<string>();
        UndoRecordName = (undoRecordName is null || string.IsNullOrWhiteSpace(undoRecordName)) ? null : undoRecordName.Trim();
    }

    /// <summary>A refusal that changed nothing and wrote nothing.</summary>
    public static RhinoRenderResult Refused(RhinoRenderOperationKind operation, string documentId, string reason) =>
        new(operation, documentId, refusals: new[] { reason });
}
