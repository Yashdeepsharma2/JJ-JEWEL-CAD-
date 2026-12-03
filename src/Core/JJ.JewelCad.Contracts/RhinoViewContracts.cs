using JJ.JewelCad.Domain.Measurement;

namespace JJ.JewelCad.Contracts;

/// <summary>The direction a drawing view is projected from.</summary>
public enum RhinoViewDirection
{
    Front,
    Back,
    Top,
    Bottom,
    Left,
    Right,
    Isometric,

    /// <summary>
    /// A section view. It is a direction so a caller can name it, but the projection service refuses it: a section is a cut
    /// through a body, not a view from a side, and drawing a section as an isometric view would label a lie.
    /// </summary>
    Section,

    /// <summary>A detail view: an enlarged crop of another view. Also refused as a projection direction.</summary>
    Detail
}

/// <summary>
/// A request to project a drawing view.
///
/// A view request names geometry, a direction, and the size of the sheet area it must fit. It does <em>not</em> name a scale:
/// the scale is derived from the sheet area and the projected size, because a caller choosing a scale independently of the space
/// available is how a drawing ends up with a view off the edge of the page.
/// </summary>
public sealed class RhinoViewRequest
{
    /// <summary>The largest number of object ids a request may name.</summary>
    public const int MaximumTargets = 200;

    /// <summary>The largest printable area accepted, in millimetres. A3 with margins is about 400 by 287.</summary>
    public const double MaximumSheetMillimeters = 2_000d;

    public RhinoViewRequest(
        RhinoViewDirection direction,
        IReadOnlyList<string>? targetObjectIds = null,
        double availableWidthMillimeters = 0d,
        double availableHeightMillimeters = 0d,
        string? documentId = null)
    {
        if (!Enum.IsDefined(typeof(RhinoViewDirection), direction))
            throw new ArgumentException("The view direction is unsupported.", nameof(direction));

        var targets = targetObjectIds ?? Array.Empty<string>();
        if (targets.Count > MaximumTargets)
            throw new ArgumentException($"At most {MaximumTargets} objects can be projected at once.", nameof(targetObjectIds));

        foreach (var id in targets)
            if (!Guid.TryParse(id, out _))
                throw new ArgumentException($"'{id}' is not a Rhino object id.", nameof(targetObjectIds));

        DocumentId = documentId;
        Direction = direction;
        TargetObjectIds = targets;
        AvailableWidthMillimeters = availableWidthMillimeters;
        AvailableHeightMillimeters = availableHeightMillimeters;
    }

    /// <summary>The runtime document to project from. The dispatcher resolves the document from this member.</summary>
    public string? DocumentId { get; }

    public RhinoViewDirection Direction { get; }

    public IReadOnlyList<string> TargetObjectIds { get; }

    /// <summary>The width of the sheet area the view must fit, in millimetres. Zero means "not specified".</summary>
    public double AvailableWidthMillimeters { get; }

    /// <summary>The height of the sheet area the view must fit, in millimetres. Zero means "not specified".</summary>
    public double AvailableHeightMillimeters { get; }

    /// <summary>
    /// Validates the request shape.
    ///
    /// An empty target list is refused here rather than producing an empty view: an empty view on a sheet looks like a body
    /// with no edges, and a reader has no way to tell that from a body that has none.
    /// </summary>
    public ServiceError? Validate()
    {
        if (Direction is RhinoViewDirection.Section or RhinoViewDirection.Detail)
            return new ServiceError(
                "view.direction.unsupported",
                $"A {Direction.ToString().ToLowerInvariant()} view is not a projection direction. A section is cut by a section " +
                "plane and a detail is a crop of another view.");

        if (TargetObjectIds.Count == 0)
            return new ServiceError(
                "view.targets.empty",
                "No geometry was named to project, so there is no view to produce. An empty view would read as a body with " +
                "no edges.");

        foreach (var id in TargetObjectIds)
            if (!Guid.TryParse(id, out _))
                return new ServiceError("view.request.invalid", $"'{id}' is not a Rhino object id.");

        if (TargetObjectIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != TargetObjectIds.Count)
            return new ServiceError("view.request.invalid", "A view request cannot repeat a target object id.");

        foreach (var (value, label) in new[]
                 {
                     (AvailableWidthMillimeters, "width"),
                     (AvailableHeightMillimeters, "height")
                 })
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return new ServiceError("view.request.invalid", $"The available sheet {label} is not a finite number.");

            if (value < 0d)
                return new ServiceError("view.request.invalid", $"The available sheet {label} cannot be negative.");

            if (value > MaximumSheetMillimeters)
                return new ServiceError(
                    "view.request.invalid",
                    $"The available sheet {label} of {value} mm exceeds the {MaximumSheetMillimeters} mm a drawing area can be.");
        }

        // Both or neither. One dimension alone cannot choose a scale, and silently treating the missing one as unbounded
        // would let a view overflow the sheet in the direction nobody specified.
        if (AvailableWidthMillimeters > 0d ^ AvailableHeightMillimeters > 0d)
            return new ServiceError(
                "view.request.invalid",
                "Both the available width and height must be given, or neither. One alone cannot choose a scale.");

        return null;
    }

    /// <summary>The domain direction, used to project.</summary>
    public DrawingViewDirection ToDrawingViewDirection() => Direction switch
    {
        RhinoViewDirection.Front => DrawingViewDirection.Front,
        RhinoViewDirection.Back => DrawingViewDirection.Back,
        RhinoViewDirection.Top => DrawingViewDirection.Top,
        RhinoViewDirection.Bottom => DrawingViewDirection.Bottom,
        RhinoViewDirection.Left => DrawingViewDirection.Left,
        RhinoViewDirection.Right => DrawingViewDirection.Right,
        RhinoViewDirection.Isometric => DrawingViewDirection.Isometric,
        _ => throw new InvalidOperationException(
            "A section or detail view has no projection direction; it must be cut or cropped, not projected.")
    };
}

/// <summary>
/// The result of projecting a view: the line work, the model extents, and the scale chosen to fit the sheet area.
///
/// The segments are carried as flat coordinate arrays because the wire contract already carries geometry that way, and a
/// drawing view of a whole necklace is thousands of segments. Nested objects per segment would triple the payload for no gain.
/// </summary>
public sealed class RhinoViewResult
{
    /// <summary>The largest number of segments a result may carry.</summary>
    public const int MaximumSegments = 60_000;

    public RhinoViewResult(
        RhinoViewDirection direction,
        IReadOnlyList<double> visibleSegmentsXy,
        IReadOnlyList<double> hiddenSegmentsXy,
        double modelWidthMillimeters,
        double modelHeightMillimeters,
        double scale,
        bool fits)
    {
        Direction = direction;
        VisibleSegmentsXy = visibleSegmentsXy ?? throw new ArgumentNullException(nameof(visibleSegmentsXy));
        HiddenSegmentsXy = hiddenSegmentsXy ?? throw new ArgumentNullException(nameof(hiddenSegmentsXy));
        ModelWidthMillimeters = modelWidthMillimeters;
        ModelHeightMillimeters = modelHeightMillimeters;
        Scale = scale;
        Fits = fits;
    }

    public RhinoViewDirection Direction { get; }

    /// <summary>Visible line work as x0, y0, x1, y1, x2, y2, … in model millimetres.</summary>
    public IReadOnlyList<double> VisibleSegmentsXy { get; }

    /// <summary>Hidden line work, same layout. Drawn dashed, never solid.</summary>
    public IReadOnlyList<double> HiddenSegmentsXy { get; }

    public double ModelWidthMillimeters { get; }

    public double ModelHeightMillimeters { get; }

    /// <summary>
    /// The drawing scale as a multiplier: 2.0 is 2:1, 0.5 is 1:2.
    ///
    /// It is a multiplier and not a fraction because <c>DrawingView.Scale</c> already means this in the domain, and two
    /// conventions for one fact is the bug this project keeps finding.
    /// </summary>
    public double Scale { get; }

    /// <summary>
    /// False when even the smallest standard scale overflows the sheet area. The view is still returned, at the smallest
    /// scale, because a jeweller needs to see that the body exists and is too big — not a refusal with nothing in it.
    /// </summary>
    public bool Fits { get; }

    /// <summary>The size the view occupies on the sheet, in millimetres.</summary>
    public (double Width, double Height) SheetSize() =>
        (ModelWidthMillimeters * Scale, ModelHeightMillimeters * Scale);

    /// <summary>Builds a result from projected geometry, choosing the largest standard scale that fits.</summary>
    public static RhinoViewResult FromGeometry(
        RhinoViewDirection direction,
        ViewGeometry geometry,
        double availableWidthMillimeters,
        double availableHeightMillimeters)
    {
        if (geometry is null) throw new ArgumentNullException(nameof(geometry));

        // With no sheet area given there is nothing to fit to, so the view is presented at 1:1 and the caller can decide.
        // Inventing a scale from nothing would place the view at a size the caller never asked for.
        double scale;
        bool fits;

        if (availableWidthMillimeters > 0d && availableHeightMillimeters > 0d)
            (scale, fits) = geometry.ChooseScale(availableWidthMillimeters, availableHeightMillimeters);
        else
            (scale, fits) = (1d, true);

        return new RhinoViewResult(
            direction,
            Flatten(geometry.Visible),
            Flatten(geometry.Hidden),
            geometry.ModelWidthMillimeters,
            geometry.ModelHeightMillimeters,
            scale,
            fits);
    }

    /// <summary>Flattens segments to the x0, y0, x1, y1, … layout the wire contract carries.</summary>
    private static double[] Flatten(IReadOnlyList<ProjectedSegment> segments)
    {
        var values = new List<double>(segments.Count * 4);
        foreach (var segment in segments)
        {
            values.Add(segment.StartXMillimeters);
            values.Add(segment.StartYMillimeters);
            values.Add(segment.EndXMillimeters);
            values.Add(segment.EndYMillimeters);
        }

        return values.ToArray();
    }
}
