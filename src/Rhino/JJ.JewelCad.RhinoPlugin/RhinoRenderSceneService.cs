using System.Drawing;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Rendering;
using JJ.JewelCad.RhinoPlugin.Rendering;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Applies rendering scenes to the live document and captures the result.
///
/// <para><b>What is verified.</b> <c>Rhino.Display.ViewCapture</c> with <c>Width</c>, <c>Height</c>, <c>DrawAxes</c>, <c>DrawGrid</c>,
/// <c>DrawGridAxes</c>, <c>ScaleScreenItems</c> and <c>TransparentBackground</c>, and its <c>CaptureToBitmap(RhinoView)</c> method, are
/// taken directly from McNeel's own published command sample (<c>SampleCsViewCapture.cs</c>). <c>RhinoDoc.Lights</c> with
/// <c>Add(Geometry.Light)</c>, <c>Modify(Guid, Geometry.Light)</c> and <c>Delete(int, bool)</c> are read from the published
/// <c>LightTable</c> declaration, and the <c>Geometry.Light</c> members from its own. <c>RhinoDoc.RenderSettings</c> with
/// <c>GroundPlane.Enabled</c>/<c>Altitude</c>, <c>TransparentBackground</c> and <c>ShadowmapLevel</c> are read from McNeel's
/// render-settings test suite.</para>
///
/// <para><b>What is not verified.</b> None of it has been compiled or run: there is no Rhino, no .NET SDK and no Windows here. Whether
/// <c>CaptureToBitmap</c> returns a usable image, and whether a captured image shows the posed scene, are unproven. Every path that cannot
/// proceed refuses with a reason, and no image is ever written in place of one that failed.</para>
///
/// <para><b>This is viewport capture, not a render-engine render.</b> It captures the active viewport at a chosen resolution, which in
/// Rhino's Rendered display mode includes materials, lights, transparency and the ground plane. It is not the full ray-traced render engine:
/// that engine's parameters are not in the inspectable SDK surface, and this service does not pretend otherwise. What it produces is a
/// real image of the real geometry, at a resolution the user chose, with the scene's lighting and materials applied. The documentation
/// calls it a viewport capture and the UI calls it a viewport capture.</para>
/// </summary>
internal sealed class RhinoRenderSceneService
{
    private readonly ILogger<RhinoRenderSceneService> _logger;

    /// <summary>Why capture is currently believed unavailable, or null. Set from the first failure and never cleared, so a recording of
    /// thirty scenes does not throw thirty times.</summary>
    private string? _captureFailure;

    /// <summary>Whether a capture has ever succeeded in this session, which is the only proof the API answers here.</summary>
    private bool _captureVerified;

    /// <summary>The lights this service created, so they can be removed without touching lights the user placed.</summary>
    private readonly List<Guid> _createdLightIds = new();
    private uint? _sceneDocument;
    private bool? _previousSkylight;

    /// <summary>The ground-plane state before the service changed it, restored on reset.</summary>
    private (bool Enabled, double Altitude)? _previousGroundPlane;

    public RhinoRenderSceneService(ILogger<RhinoRenderSceneService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>What this session reports it can do.</summary>
    public RhinoRenderCapabilities Capabilities()
    {
        var canCapture = _captureFailure is null;

        return new RhinoRenderCapabilities(
            canCaptureViewport: canCapture,
            captureUnavailableReason: _captureFailure,
            canCreateLights: true,
            canSetGroundPlane: true,
            canCaptureTransparent: canCapture,
            supportedFormats: new[] { "Png", "Jpeg", "Tiff", "Bmp" },
            verifiedInThisSession: _captureVerified,
            disclaimer: RenderPlan.AppearanceClaimRefusal);
    }

    /// <summary>
    /// Runs a rendering request.
    ///
    /// <para>Exhaustive over <see cref="RhinoRenderOperationKind"/>; an unknown kind is refused rather than defaulted to a capture, because
    /// a request from a newer desktop should not be interpreted as the operation nearest in number.</para>
    /// </summary>
    public RhinoRenderResult Execute(
        RhinoDoc document,
        RhinoRenderRequest request,
        CancellationToken cancellationToken)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (request is null) throw new ArgumentNullException(nameof(request));

        var documentId = request.DocumentId ?? string.Empty;

        switch (request.Operation)
        {
            case RhinoRenderOperationKind.Capabilities:
                return new RhinoRenderResult(
                    RhinoRenderOperationKind.Capabilities,
                    documentId,
                    capabilities: Capabilities());

            case RhinoRenderOperationKind.ApplyScene:
            {
                var (created, warnings, error) = ApplyScene(
                    document, BuildSceneFrom(request), request.PieceRadiusMm,
                    (request.PieceCentreX, request.PieceCentreY, request.PieceCentreZ), cancellationToken);

                return error is null
                    ? new RhinoRenderResult(
                        RhinoRenderOperationKind.ApplyScene, documentId,
                        createdLightIds: created, warnings: warnings,
                        undoRecordName: ContextName(request))
                    : RhinoRenderResult.Refused(RhinoRenderOperationKind.ApplyScene, documentId, error);
            }

            case RhinoRenderOperationKind.ResetScene:
            {
                var (removed, error) = ResetEnvironment(document);

                return error is null
                    ? new RhinoRenderResult(
                        RhinoRenderOperationKind.ResetScene, documentId,
                        warnings: new[] { $"Removed {removed} light(s) this session created and restored the ground plane." },
                        undoRecordName: "JJ Jewel CAD: reset rendering environment")
                    : RhinoRenderResult.Refused(RhinoRenderOperationKind.ResetScene, documentId, error);
            }

            case RhinoRenderOperationKind.CaptureImage:
                return Capture(document, request, documentId, cancellationToken);

            case RhinoRenderOperationKind.ApplyAndCapture:
            {
                var (_, warnings, error) = ApplyScene(
                    document, BuildSceneFrom(request), request.PieceRadiusMm,
                    (request.PieceCentreX, request.PieceCentreY, request.PieceCentreZ), cancellationToken);

                if (error is not null)
                    return RhinoRenderResult.Refused(RhinoRenderOperationKind.ApplyAndCapture, documentId, error);

                var captured = Capture(document, request, documentId, cancellationToken);

                // The apply warnings travel with the capture result so a user learns about a dropped light in the same answer as the image.
                return warnings.Count == 0
                    ? captured
                    : new RhinoRenderResult(
                        captured.Operation, captured.DocumentId, captured.Capabilities, captured.CreatedLightIds,
                        captured.ImagePath, captured.ImageWidth, captured.ImageHeight, captured.ImageByteCount,
                        warnings.Concat(captured.Warnings).ToArray(), captured.Refusals, captured.UndoRecordName);
            }

            default:
                return RhinoRenderResult.Refused(request.Operation, documentId,
                    "The rendering operation is unsupported by this host. Update the Rhino plugin.");
        }
    }

    private RhinoRenderResult Capture(
        RhinoDoc document,
        RhinoRenderRequest request,
        string documentId,
        CancellationToken cancellationToken)
    {
        var output = BuildOutput(request, out var outputError);
        if (output is null)
            return RhinoRenderResult.Refused(request.Operation, documentId, outputError!);

        var (path, error) = CaptureAndWrite(document, output, cancellationToken);

        if (error is not null || path is null)
            return RhinoRenderResult.Refused(request.Operation, documentId, error ?? "The capture produced no file.");

        // The dimensions and size are read back from what was written, not assumed from what was asked for.
        var info = new System.IO.FileInfo(path);
        var (width, height) = ReadDimensions(path);

        return new RhinoRenderResult(
            request.Operation,
            documentId,
            imagePath: path,
            imageWidth: width,
            imageHeight: height,
            imageByteCount: info.Exists ? info.Length : 0,
            warnings: info.Exists
                ? Array.Empty<string>()
                : new[] { $"The capture reported '{path}' but the file is not on disk, so nothing is claimed about it." });
    }

    private static (int Width, int Height) ReadDimensions(string path)
    {
        try
        {
            using var image = Image.FromFile(path);
            return (image.Width, image.Height);
        }
        catch
        {
            return (0, 0);
        }
    }

    private static RenderOutput? BuildOutput(RhinoRenderRequest request, out string? error)
    {
        error = null;

        try
        {
            var format = request.Format.ToLowerInvariant() switch
            {
                "jpeg" or "jpg" => RenderOutputFormat.Jpeg,
                "tiff" or "tif" => RenderOutputFormat.Tiff,
                "bmp" => RenderOutputFormat.Bmp,
                _ => RenderOutputFormat.Png
            };

            var path = request.OutputPath!;
            var directory = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
            var name = System.IO.Path.GetFileNameWithoutExtension(path);

            return RenderOutput.Create(
                request.WidthPixels,
                request.HeightPixels,
                format,
                RenderTier.Standard,
                request.JpegQuality,
                request.TransparentBackground,
                directory,
                name);
        }
        catch (Exception exception)
        {
            error = "The output could not be prepared: " + exception.Message;
            return null;
        }
    }

    /// <summary>
    /// Rebuilds the domain scene from the request.
    ///
    /// The contract carries flat numbers; the domain type validates them again, which is the point — a value that survived deserialisation
    /// is checked before it reaches a document.
    /// </summary>
    private static RenderScene BuildSceneFrom(RhinoRenderRequest request)
    {
        var lights = new List<StudioLightDefinition>();

        foreach (var light in request.Lights)
        {
            var kind = light.Kind.ToLowerInvariant() switch
            {
                "strip" => StudioLightKind.Strip,
                "arealight" or "area" => StudioLightKind.AreaLight,
                "directional" => StudioLightKind.Directional,
                "point" => StudioLightKind.Point,
                "spot" => StudioLightKind.Spot,
                _ => StudioLightKind.Softbox
            };

            var purpose = light.Purpose.ToLowerInvariant() switch
            {
                "fill" => StudioLightPurpose.Fill,
                "rim" => StudioLightPurpose.Rim,
                "sparkle" => StudioLightPurpose.Sparkle,
                "background" => StudioLightPurpose.Background,
                "ambient" => StudioLightPurpose.Ambient,
                _ => StudioLightPurpose.Key
            };

            lights.Add(StudioLightDefinition.Create(
                light.Id,
                light.Name,
                kind,
                purpose,
                light.Intensity,
                AppearanceColourRef.Create(light.ColourRed, light.ColourGreen, light.ColourBlue),
                light.AzimuthDegrees,
                light.ElevationDegrees,
                light.DistanceMultiplier,
                light.SizeMultiplier,
                light.CastsShadow,
                light.ShadowIntensity));
        }

        var floor = request.GroundPlaneShadowOnly
            ? StudioFloor.ShadowCatching
            : (request.GroundPlaneEnabled ? StudioFloor.Matte : StudioFloor.None);

        return RenderScene.Create(
            "scene.from.request",
            request.SceneName ?? "Scene",
            CameraCompositions.ById(CameraCompositions.ThreeQuarterId)!,
            lights,
            StudioBackdrop.Solid(AppearanceColourRef.Create(245, 245, 245)),
            floor,
            EnvironmentLighting.Create(useSkylight: request.SkylightEnabled));
    }

    private static string ContextName(RhinoRenderRequest request) =>
        "JJ Jewel CAD scene: " + (request.SceneName ?? "unnamed");

    /// <summary>
    /// Applies a scene's lighting, environment and ground plane to the document, inside one undo record.
    ///
    /// <para>Returns the ids of lights it created and any warnings. The previous ground-plane state is recorded so
    /// <see cref="ResetEnvironment"/> can put it back; the document is otherwise left as the scene describes it, which is what "apply a
    /// scene" means.</para>
    /// </summary>
    public (IReadOnlyList<string> CreatedLightIds, IReadOnlyList<string> Warnings, string? Error) ApplyScene(
        RhinoDoc document,
        RenderScene scene,
        double pieceRadiusMm,
        (double X, double Y, double Z) pieceCentre,
        CancellationToken cancellationToken)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (scene is null) throw new ArgumentNullException(nameof(scene));

        cancellationToken.ThrowIfCancellationRequested();
        if (_sceneDocument.HasValue && _sceneDocument.Value != document.RuntimeSerialNumber)
            return (Array.Empty<string>(), Array.Empty<string>(), "This service owns scene state in another document. Reset it there before applying a different document; no cross-document light/ground-plane state reuse.");
        var problems = scene.ReadinessProblems();
        if (problems.Count > 0)
            return (Array.Empty<string>(), Array.Empty<string>(), string.Join(" ", problems));

        var warnings = new List<string>();
        var created = new List<string>();

        var undoSerial = document.BeginUndoRecord("JJ Jewel CAD scene: " + scene.Name);
        if(undoSerial==0)return (Array.Empty<string>(),Array.Empty<string>(),"Cannot open scene undo record; no changes requested.");
        _sceneDocument=document.RuntimeSerialNumber;
        try
        {
            // Existing lights this service created are removed first, so applying a second scene replaces the rig rather than adding a
            // third key light on top of two others.
            RemoveCreatedLights(document);

            foreach (var light in scene.Lights)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    warnings.Add("The scene was cancelled part-way; the lights added before that point stay in the document.");
                    break;
                }

                var geometry = BuildLight(light, pieceCentre, pieceRadiusMm, warnings);
                if (geometry is null) continue;

                var index = document.Lights.Add(geometry);
                if (index < 0)
                {
                    warnings.Add($"The {light.Name} light could not be added to the document.");
                    continue;
                }

                var lightObject = document.Lights[index];
                if (lightObject is not null)
                {
                    _createdLightIds.Add(lightObject.Id);
                    created.Add(lightObject.Id.ToString());
                }
            }

            ApplyGroundPlane(document, scene.Floor, pieceCentre, pieceRadiusMm, warnings);

            // The sun and skylight are document settings, not scene objects. They are set from the environment record so a scene's
            // ambient intent reaches the document rather than only the scene.
            _previousSkylight ??= document.RenderSettings.Skylight.Enabled;
            ApplyEnvironment(document, scene.Environment, warnings);
        }
        catch (Exception exception)
        {
            document.EndUndoRecord(undoSerial);
            _logger.LogError(new EventId(4601, "RenderSceneApplyFailed"), exception, "A rendering scene could not be applied.");
            return (Array.AsReadOnly(created.ToArray()), Array.AsReadOnly(warnings.ToArray()),
                "The scene could not be applied: " + exception.Message);
        }
        finally
        {
            if (document.UndoRecordingIsActive) document.EndUndoRecord(undoSerial);
        }

        document.Views.Redraw();
        return (Array.AsReadOnly(created.ToArray()), Array.AsReadOnly(warnings.ToArray()), null);
    }

    /// <summary>
    /// Captures the active viewport and writes it to the output's path.
    ///
    /// <para>A failed capture or a failed write is a refusal naming the reason, never a path to a file that does not exist. The image is
    /// captured at the tier's render resolution and downscaled by the writer when the tier asks for it.</para>
    /// </summary>
    public (string? FilePath, string? Error) CaptureAndWrite(
        RhinoDoc document,
        RenderOutput output,
        CancellationToken cancellationToken)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (output is null) throw new ArgumentNullException(nameof(output));

        if (_captureFailure is not null)
            return (null, "This session cannot capture the viewport: " + _captureFailure);

        if (cancellationToken.IsCancellationRequested)
            return (null, "The render was cancelled before it started.");

        var view = document.Views.ActiveView;
        if (view is null)
            return (null, "There is no active viewport to capture. Open a viewport first.");

        var (renderWidth, renderHeight) = output.RenderResolution;

        Bitmap? bitmap = null;
        try
        {
            view.Redraw();

            var capture = new ViewCapture
            {
                Width = renderWidth,
                Height = renderHeight,

                // Grid, axes and screen-space items are removed from the image: they are modelling aids, and a captured image for a
                // catalogue must contain the piece and the scene, not the software's furniture.
                DrawAxes = false,
                DrawGrid = false,
                DrawGridAxes = false,
                ScaleScreenItems = false,

                TransparentBackground = output.TransparentBackground
            };

            bitmap = capture.CaptureToBitmap(view);

            if (bitmap is null)
            {
                _captureFailure = "ViewCapture.CaptureToBitmap returned no image for this viewport. Nothing was written rather than " +
                                  "an empty file being written in its place.";
                return (null, _captureFailure);
            }

            var result = RenderImageWriter.Write(bitmap, output, cancellationToken);

            if (!result.Succeeded)
            {
                return (null, result.Failure ?? "The image could not be written, and the writer did not say why.");
            }

            _captureVerified = true;
            return (result.Path, null);
        }
        catch (Exception exception)
        {
            _captureFailure = "Capturing the viewport failed: " + exception.Message +
                              " No image was written, and later captures in this session will not retry a call that threw.";
            _logger.LogError(new EventId(4602, "RenderCaptureFailed"), exception, "A viewport capture failed.");
            return (null, _captureFailure);
        }
        finally
        {
            bitmap?.Dispose();
        }
    }

    /// <summary>
    /// Removes the lights this service created and restores the ground plane.
    ///
    /// Never touches a light the user placed: only the ids this service recorded are removed, which is why the ids are kept rather than
    /// deleting every light in the document.
    /// </summary>
    public (int LightsRemoved, string? Error) ResetEnvironment(RhinoDoc document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        if(_sceneDocument.HasValue&&_sceneDocument.Value!=document.RuntimeSerialNumber)return (0,"Scene state belongs to another document; reset it in its original document.");
        try
        {
            var undoSerial = document.BeginUndoRecord("JJ Jewel CAD: reset rendering environment");
            if(undoSerial==0)return (0,"Cannot open scene reset undo record; no changes requested.");
            try
            {
                var removed = RemoveCreatedLights(document);

                if (_previousGroundPlane is { } previous)
                {
                    var groundPlane = document.RenderSettings.GroundPlane;
                    groundPlane.Enabled = previous.Enabled;
                    groundPlane.Altitude = previous.Altitude;
                    _previousGroundPlane = null;
                }

                if(_previousSkylight is bool previousSky){document.RenderSettings.Skylight.Enabled=previousSky;_previousSkylight=null;}
                if(_createdLightIds.Count==0)_sceneDocument=null;
                document.Views.Redraw();
                return (removed, _createdLightIds.Count==0?null:"Some owned lights could not be deleted; retained for explicit retry.");
            }
            finally
            {
                if (document.UndoRecordingIsActive) document.EndUndoRecord(undoSerial);
            }
        }
        catch (Exception exception)
        {
            return (0, "The rendering environment could not be reset: " + exception.Message);
        }
    }

    /// <summary>Whether a capture has ever succeeded in this session.</summary>
    public bool CaptureVerified => _captureVerified;

    private int RemoveCreatedLights(RhinoDoc document)
    {
        var removed = 0;

        foreach (var id in _createdLightIds.ToArray())
        {
            // LightTable exposes Find(Guid, bool) returning an index and FindIndex(int) returning the object; there is no FindId.
            var index = document.Lights.Find(id, ignoreDeleted: true);
            if (index < 0) { _createdLightIds.Remove(id); continue; }

            var light = document.Lights.FindIndex(index);
            if (light is null) continue;

            if (document.Lights.Delete(light.Index, quiet: true)) { removed++; _createdLightIds.Remove(id); }
        }

        // Retain failed deletions rather than forgetting document lights we still own.
        return removed;
    }

    /// <summary>
    /// Builds a Rhino light from a scene light.
    ///
    /// The position is polar-relative to the piece, which is what makes a rig reusable: a light at two piece radii lands correctly on a ring
    /// and on a necklace.
    /// </summary>
    private static Rhino.Geometry.Light? BuildLight(
        StudioLightDefinition definition,
        (double X, double Y, double Z) centre,
        double pieceRadiusMm,
        List<string> warnings)
    {
        var light = new Rhino.Geometry.Light
        {
            Name = definition.Name,
            Intensity = definition.Intensity,
            ShadowIntensity = definition.CastsShadow ? definition.ShadowIntensity : 0d
        };

        light.Diffuse = System.Drawing.Color.FromArgb(definition.Colour.Red, definition.Colour.Green, definition.Colour.Blue);
        light.Specular = light.Diffuse;

        var position = definition.PositionFor(centre, pieceRadiusMm);
        var target = new Point3d(centre.X, centre.Y, centre.Z);

        switch (definition.Kind)
        {
            case StudioLightKind.Directional:
            {
                // A directional light has a direction and no position. The direction is from the virtual position toward the piece.
                var virtualPosition = StudioLightDefinition
                    .Create(definition.Id, definition.Name, StudioLightKind.Point, definition.Purpose,
                        definition.Intensity, definition.Colour, definition.AzimuthDegrees, definition.ElevationDegrees,
                        distanceMultiplier: 5d, sizeMultiplier: definition.SizeMultiplier,
                        castsShadow: definition.CastsShadow, shadowIntensity: definition.ShadowIntensity)
                    .PositionFor(centre, pieceRadiusMm);

                if (virtualPosition is not { } from)
                {
                    warnings.Add($"The {definition.Name} light has no direction, so it was skipped.");
                    return null;
                }

                light.LightStyle = LightStyle.WorldDirectional;
                light.Location = new Point3d(from.X, from.Y, from.Z);
                light.Direction = new Vector3d(target.X - from.X, target.Y - from.Y, target.Z - from.Z);
                break;
            }

            case StudioLightKind.Point:
                light.LightStyle = LightStyle.WorldPoint;
                light.Location = new Point3d(position!.Value.X, position.Value.Y, position.Value.Z);
                break;

            case StudioLightKind.Spot:
                light.LightStyle = LightStyle.WorldSpot;
                light.Location = new Point3d(position!.Value.X, position.Value.Y, position.Value.Z);
                light.Direction = new Vector3d(target.X - position.Value.X, target.Y - position.Value.Y, target.Z - position.Value.Z);
                light.SpotAngleRadians = Math.PI / 6d;
                break;

            case StudioLightKind.Strip:
                light.LightStyle = LightStyle.WorldLinear;
                light.Location = new Point3d(position!.Value.X, position.Value.Y, position.Value.Z);
                // A linear light needs a length; the direction is tangential to the piece so the strip runs across the surface.
                light.Length = new Vector3d(0d, 0d, definition.SizeMm(pieceRadiusMm));
                light.Direction = new Vector3d(target.X - position.Value.X, target.Y - position.Value.Y, target.Z - position.Value.Z);
                break;

            case StudioLightKind.Softbox:
            case StudioLightKind.AreaLight:
            default:
            {
                light.LightStyle = LightStyle.WorldRectangular;
                light.Location = new Point3d(position!.Value.X, position.Value.Y, position.Value.Z);
                light.Direction = new Vector3d(target.X - position.Value.X, target.Y - position.Value.Y, target.Z - position.Value.Z);

                var size = definition.SizeMm(pieceRadiusMm);
                light.Width = new Vector3d(size, 0d, 0d);
                light.Length = new Vector3d(0d, size, 0d);
                break;
            }
        }

        return light;
    }

    private void ApplyGroundPlane(
        RhinoDoc document,
        StudioFloor floor,
        (double X, double Y, double Z) centre,
        double pieceRadiusMm,
        List<string> warnings)
    {
        try
        {
            var groundPlane = document.RenderSettings.GroundPlane;

            // Record the user's own setting once, before this service changes anything, so a reset puts back what was there rather than
            // whatever this service last set.
            _previousGroundPlane ??= (groundPlane.Enabled, groundPlane.Altitude);

            groundPlane.Enabled = floor.IsVisible || floor.CatchesShadow;

            // Shadow-only ground plane: the surface catches light and casts shadow but is not itself rendered. That is what gives a
            // floating-piece catalogue shot its grounding without a visible floor edge.
            groundPlane.ShadowOnly = floor.Kind == FloorKind.ShadowCatching;

            // Altitude is absolute in the document, not relative, so the floor is placed just below the piece's lowest point.
            groundPlane.Altitude = centre.Z - (pieceRadiusMm / 2d) - floor.HeightBelowPieceMm;
        }
        catch (Exception exception)
        {
            warnings.Add(
                "The ground plane could not be set, so the piece may render without a floor: " + exception.Message);
        }
    }

    private static void ApplyEnvironment(RhinoDoc document, EnvironmentLighting environment, List<string> warnings)
    {
        try
        {
            var skylight = document.RenderSettings.Skylight;
            skylight.Enabled = environment.UseSkylight;

            // An environment image is passed to the host's render settings and the host is trusted to report failure. The SDK surface this
            // build can read exposes environment ids rather than image paths, so the path is recorded on the scene and the host applies
            // what it can; the scene does not claim the image is in effect.
            if (environment.UsesImage)
            {
                warnings.Add(
                    $"The environment image '{environment.EnvironmentImagePath}' is recorded on the scene. This host applies environment " +
                    "images through Rhino's own environment settings, which this build cannot set by path; the image is not guaranteed " +
                    "to be in effect. Check the render settings in Rhino.");
            }
        }
        catch (Exception exception)
        {
            warnings.Add("The environment could not be applied: " + exception.Message);
        }
    }
}
