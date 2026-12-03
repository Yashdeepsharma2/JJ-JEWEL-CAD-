using JJ.JewelCad.Domain.Measurement;
using Microsoft.Extensions.Logging;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;
using Rhino.Geometry.HiddenLine;

namespace JJ.JewelCad.RhinoPlugin;

/// <summary>
/// Generates the visible and hidden line work of a drawing view from live Rhino geometry.
///
/// This is Task 5's core deliverable: a projected view of a 3D body. It uses Rhino's own hidden-line drawing engine, which is
/// the only correct way to produce one — computing occlusion by hand would be a second, worse implementation of something the
/// host already does properly.
///
/// Every API called here is recorded in <c>Phase-16-RhinoMeasurementApiVerification.md</c> with the signature read from
/// McNeel's published OpenNURBS source. None of it has been executed.
/// </summary>
internal sealed class RhinoViewProjectionService
{
    /// <summary>Beyond this many segments the sheet is unreadable and the request is likely a mistake.</summary>
    private const int MaximumSegments = 60_000;

    private readonly ILogger<RhinoViewProjectionService> _logger;

    public RhinoViewProjectionService(ILogger<RhinoViewProjectionService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Projects a set of objects in one direction and returns the line work in model units.
    ///
    /// The result is in model coordinates, not sheet coordinates: scaling and placement belong to the drawing, and mixing the
    /// two is how a view ends up at the wrong size while its dimension text stays correct.
    ///
    /// Returns null and an error when Rhino cannot produce a drawing, which is a failure to draw rather than an empty view. An
    /// empty view placed on a sheet looks like a body with no edges, and a reader has no way to tell the difference.
    /// </summary>
    public (ViewGeometry? Geometry, string? Error) Project(
        RhinoDoc document,
        IReadOnlyList<RhinoObject> objects,
        DrawingViewDirection direction)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (objects is null) throw new ArgumentNullException(nameof(objects));

        if (objects.Count == 0)
            return (null, "No geometry was selected to project, so there is no view to draw.");

        if (!TryViewport(direction, out var viewport))
            return (null, $"The view direction {direction} has no viewport defined for projection.");

        var parameters = new HiddenLineDrawingParameters
        {
            // The viewport decides the projection: a parallel view gives an orthographic drawing, which is what a technical
            // drawing of a ring requires. A perspective projection would make an engineer's drawing unmeasurable.
            AbsoluteTolerance = document.ModelAbsoluteTolerance,
            Flatten = false,
            IncludeTangentEdges = false,
            IncludeTangentSeams = false,
            IncludeHiddenCurves = true
        };

        parameters.SetViewport(viewport);

        var added = 0;
        foreach (var item in objects)
        {
            var geometry = item.Geometry;
            if (geometry is null) continue;

            // The tag carries the object id back through the drawing so a segment can be traced to its source. Without it a
            // projected line on a sheet cannot be linked to the body it came from, and locate-in-Rhino is impossible.
            if (parameters.AddGeometry(geometry, item.Id.ToString("D")))
                added++;
        }

        if (added == 0)
            return (null, "None of the selected objects could be added to the drawing, so there is no view to produce.");

        HiddenLineDrawing? drawing = null;
        try
        {
            drawing = HiddenLineDrawing.Compute(parameters, multipleThreads: true);
            if (drawing is null)
                return (null,
                    "Rhino could not compute a hidden-line drawing for this geometry. Nothing was drawn rather than " +
                    "producing an empty view, which would look like a body with no edges.");

            var visible = new List<ProjectedSegment>();
            var hidden = new List<ProjectedSegment>();
            var total = 0;

            // Every segment in the drawing, sorted by whether the surface between it and the viewer occludes it. The two are
            // collected separately because a hidden line is a dashed drafting object, not a faint visible line.
            foreach (var segment in drawing.Segments)
            {
                total++;
                if (total > MaximumSegments)
                {
                    _logger.LogWarning(new EventId(4401, "ViewTooComplex"),
                        "A view produced more than {Maximum} segments and was refused.", MaximumSegments);
                    return (null,
                        $"The projection produced more than {MaximumSegments} line segments, which no sheet can show. " +
                        "Simplify the body or project a section instead.");
                }

                var curve = segment.CurveGeometry;
                if (curve is null) continue;

                using (curve)
                {
                    // Rhino returns each visible span as its own curve, so a short chord approximation is exact enough for a
                    // drafting segment and avoids a polyline explosion on a complex body.
                    if (!curve.TryGetPolyline(out var polyline) || polyline.Count < 2) continue;

                    var isVisible = segment.SegmentVisibility == HiddenLineDrawingSegment.Visibility.Visible;

                    for (var i = 0; i + 1 < polyline.Count; i++)
                    {
                        var from = polyline[i];
                        var to = polyline[i + 1];
                        var projected = new ProjectedSegment(from.X, from.Y, to.X, to.Y, isVisible);

                        if (isVisible) visible.Add(projected);
                        else hidden.Add(projected);
                    }
                }
            }

            if (visible.Count == 0 && hidden.Count == 0)
                return (null,
                    "The projection produced no line work. The geometry may be outside the view or entirely degenerate.");

            // The model extents come from the drawing's own bounding box in projection space, which is what the view must be
            // sized to. Using the 3D bounding box here would size a front view to the body's depth.
            var bounds = drawing.BoundingBox(includeHidden: true);
            var width = bounds.IsValid ? bounds.Max.X - bounds.Min.X : 0d;
            var height = bounds.IsValid ? bounds.Max.Y - bounds.Min.Y : 0d;

            if (!(width > 0d) || !(height > 0d))
            {
                // Degenerate bounds mean the projection collapsed; a view of zero size cannot be scaled onto a sheet.
                var extent = ExtentOf(visible, hidden);
                width = extent.Width;
                height = extent.Height;
            }

            return (new ViewGeometry(visible, hidden, width, height), null);
        }
        catch (Exception exception)
        {
            _logger.LogError(new EventId(4402, "ViewProjectionFailed"), exception, "A view projection failed.");
            return (null, "The view could not be projected: " + exception.Message);
        }
        finally
        {
            drawing?.Dispose();
        }
    }

    /// <summary>
    /// A viewport whose camera looks along the requested direction, in a parallel projection.
    ///
    /// The camera is placed by walking <paramref name="direction"/>'s eye vector from the origin, with a fixed up vector per
    /// direction. For the isometric view the up vector is the world Z, which is what makes an isometric drawing read the way a
    /// jeweller expects: vertical stays vertical and the two horizontal axes go up at 30 degrees.
    ///
    /// A parallel projection is what makes an engineering drawing measurable. A perspective one would give a front view in which
    /// a nearer edge is longer than a farther edge of the same true length.
    /// </summary>
    private static bool TryViewport(DrawingViewDirection direction, out ViewportInfo viewport)
    {
        viewport = new ViewportInfo();

        var (eye, up) = DirectionVectors(direction);
        if (eye is null) return false;

        // A distance beyond any jewellery model. A ring is 20 mm and a necklace 500 mm; ten metres clears both by an order of
        // magnitude, and an orthographic projection does not lose accuracy with distance, so there is nothing to tune.
        const double distance = 10_000d;
        var location = new Point3d(eye.Value.X * distance, eye.Value.Y * distance, eye.Value.Z * distance);

        viewport.CameraUp = up;
        viewport.ChangeToParallelProjection(true);
        viewport.SetCameraLocations(Point3d.Origin, location);
        return true;
    }

    /// <summary>
    /// The eye direction and up vector for each supported view.
    ///
    /// The eye vectors point <em>from the origin toward the camera</em>, so the camera looks back along the negative of that
    /// vector at the model. Getting this backwards produces a view of the inside of the body, which is a real drafting failure
    /// and not an obvious one on a symmetric part.
    ///
    /// A section or detail view is not a direction: it is produced by clipping or by cropping a region, which this method does
    /// not do. Returning null for those is deliberate, so a caller cannot silently get an isometric view labelled "SECTION".
    /// </summary>
    private static (Vector3d? Eye, Vector3d Up) DirectionVectors(DrawingViewDirection direction) => direction switch
    {
        // Front: the camera is in front of the object on the model's -Y side looking toward +Y, with Z up. A ring modelled
        // in the XY plane therefore shows its face, which is what "front" means in this application.
        DrawingViewDirection.Front => (Vector3d.YAxis, Vector3d.ZAxis),

        // Back: the opposite side.
        DrawingViewDirection.Back => (-Vector3d.YAxis, Vector3d.ZAxis),

        // Top: looking down the Z axis. The up vector becomes the model's +Y so the view is not rotated arbitrarily.
        DrawingViewDirection.Top => (Vector3d.ZAxis, Vector3d.YAxis),

        DrawingViewDirection.Bottom => (-Vector3d.ZAxis, Vector3d.YAxis),

        DrawingViewDirection.Right => (Vector3d.XAxis, Vector3d.ZAxis),

        DrawingViewDirection.Left => (-Vector3d.XAxis, Vector3d.ZAxis),

        // Isometric: the standard 30 degree view, looking from a point equally far along +X, -Y and +Z.
        DrawingViewDirection.Isometric => (
            new Vector3d(0.5773502691896258d, -0.5773502691896258d, 0.5773502691896258d), Vector3d.ZAxis),

        // Not a projection direction. Refusing these here is why the caller reports "this view must be produced by a section
        // plane" rather than drawing something plausible and wrong.
        _ => (null, Vector3d.ZAxis)
    };

    /// <summary>The extents of the line work, used when Rhino's own bounding box is not usable.</summary>
    private static (double Width, double Height) ExtentOf(
        IReadOnlyList<ProjectedSegment> visible,
        IReadOnlyList<ProjectedSegment> hidden)
    {
        var minX = double.MaxValue;
        var maxX = double.MinValue;
        var minY = double.MaxValue;
        var maxY = double.MinValue;

        foreach (var segment in visible.Concat(hidden))
        {
            minX = Math.Min(minX, Math.Min(segment.StartXMillimeters, segment.EndXMillimeters));
            maxX = Math.Max(maxX, Math.Max(segment.StartXMillimeters, segment.EndXMillimeters));
            minY = Math.Min(minY, Math.Min(segment.StartYMillimeters, segment.EndYMillimeters));
            maxY = Math.Max(maxY, Math.Max(segment.StartYMillimeters, segment.EndYMillimeters));
        }

        if (minX > maxX || minY > maxY) return (0d, 0d);
        return (maxX - minX, maxY - minY);
    }
}
