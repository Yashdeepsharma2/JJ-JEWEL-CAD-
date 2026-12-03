namespace JJ.JewelCad.Domain.Measurement;

/// <summary>
/// A projected line segment on a drawing sheet: what a view is actually made of.
///
/// Segments are held separately by visibility because that is what makes a technical drawing readable. A hidden line is not
/// simply a faint visible line — it is a different drafting object, drawn dashed, and a drawing that merged the two would be
/// unreadable in exactly the place it matters most: where a bore passes behind a shank.
/// </summary>
public sealed class ProjectedSegment
{
    public ProjectedSegment(
        double startXMillimeters,
        double startYMillimeters,
        double endXMillimeters,
        double endYMillimeters,
        bool isVisible)
    {
        if (double.IsNaN(startXMillimeters) || double.IsInfinity(startXMillimeters) ||
            double.IsNaN(startYMillimeters) || double.IsInfinity(startYMillimeters) ||
            double.IsNaN(endXMillimeters) || double.IsInfinity(endXMillimeters) ||
            double.IsNaN(endYMillimeters) || double.IsInfinity(endYMillimeters))
            throw new DomainValidationException("A projected segment must have finite sheet coordinates.");

        StartXMillimeters = startXMillimeters;
        StartYMillimeters = startYMillimeters;
        EndXMillimeters = endXMillimeters;
        EndYMillimeters = endYMillimeters;
        IsVisible = isVisible;
    }

    /// <summary>Sheet coordinates, in millimetres, relative to the view's origin.</summary>
    public double StartXMillimeters { get; }
    public double StartYMillimeters { get; }
    public double EndXMillimeters { get; }
    public double EndYMillimeters { get; }

    /// <summary>
    /// True when the segment is not occluded by geometry between it and the viewer. Hidden segments are drawn dashed and are
    /// still part of the drawing: dropping them removes the information that there is a hole behind the surface.
    /// </summary>
    public bool IsVisible { get; }

    public double LengthMillimeters => Math.Sqrt(
        ((EndXMillimeters - StartXMillimeters) * (EndXMillimeters - StartXMillimeters))
        + ((EndYMillimeters - StartYMillimeters) * (EndYMillimeters - StartYMillimeters)));
}

/// <summary>
/// The visible and hidden line work of one view, before it is placed on a sheet.
///
/// Kept separate from <see cref="DrawingView"/> because generating the line work is the expensive, host-dependent part and
/// placing it on a sheet is the cheap, testable part. Separating them means the layout can be tested with synthetic segments
/// and the projection can be tested once, on a body whose outline is known.
/// </summary>
public sealed class ViewGeometry
{
    public ViewGeometry(
        IReadOnlyList<ProjectedSegment> visible,
        IReadOnlyList<ProjectedSegment> hidden,
        double modelWidthMillimeters,
        double modelHeightMillimeters)
    {
        Visible = visible ?? throw new ArgumentNullException(nameof(visible));
        Hidden = hidden ?? throw new ArgumentNullException(nameof(hidden));

        if (!(modelWidthMillimeters >= 0d) || !(modelHeightMillimeters >= 0d)
            || double.IsNaN(modelWidthMillimeters) || double.IsNaN(modelHeightMillimeters))
            throw new DomainValidationException("A view's model extents cannot be negative or non-finite.");

        ModelWidthMillimeters = modelWidthMillimeters;
        ModelHeightMillimeters = modelHeightMillimeters;
    }

    /// <summary>The segments the viewer can see.</summary>
    public IReadOnlyList<ProjectedSegment> Visible { get; }

    /// <summary>The segments occluded by geometry. Drawn dashed; never dropped.</summary>
    public IReadOnlyList<ProjectedSegment> Hidden { get; }

    /// <summary>The width of the projected model, in model units.</summary>
    public double ModelWidthMillimeters { get; }

    /// <summary>The height of the projected model, in model units.</summary>
    public double ModelHeightMillimeters { get; }

    /// <summary>True when the projection produced any line work at all.</summary>
    public bool HasGeometry => Visible.Count > 0 || Hidden.Count > 0;

    /// <summary>
    /// The projected size at a given scale.
    ///
    /// This is the one place the scale direction is applied, and it follows <see cref="DrawingView.Scale"/>: the sheet size is
    /// the model size multiplied by the scale.
    /// </summary>
    public (double Width, double Height) ProjectedSize(double scale)
    {
        if (!(scale > 0d) || double.IsNaN(scale))
            throw new DomainValidationException("A scale must be positive.", nameof(scale));
        return (ModelWidthMillimeters * scale, ModelHeightMillimeters * scale);
    }

    /// <summary>
    /// Chooses the largest standard scale at which the projection fits a given area of sheet.
    ///
    /// Standard scales are preferred over an arbitrary fit because a drawing at 1:2.37 is a drawing nobody can measure from
    /// with a rule, and a workshop does that. If even the smallest standard scale does not fit, the smallest is returned and
    /// the caller is expected to say the view does not fit rather than to shrink it silently.
    /// </summary>
    public (double Scale, bool Fits) ChooseScale(double availableWidthMillimeters, double availableHeightMillimeters)
    {
        if (!(availableWidthMillimeters > 0d) || !(availableHeightMillimeters > 0d))
            throw new DomainValidationException("The available area must be positive.");

        if (!HasGeometry || ModelWidthMillimeters <= 0d || ModelHeightMillimeters <= 0d)
            return (1d, false);

        foreach (var scale in StandardScales)
        {
            if (ModelWidthMillimeters * scale <= availableWidthMillimeters
                && ModelHeightMillimeters * scale <= availableHeightMillimeters)
                return (scale, true);
        }

        return (StandardScales[StandardScales.Count - 1], false);
    }

    /// <summary>
    /// The scales a jewellery drawing actually uses, largest first.
    ///
    /// A ring is drawn at 1:1 or enlarged; a necklace is reduced. The list stops at 1:20 because beyond that a jewellery
    /// detail is not a drawing, and it stops at 5:1 because beyond that the line work is thicker than the feature.
    /// </summary>
    public static IReadOnlyList<double> StandardScales { get; } = new[]
    {
        5d, 4d, 3d, 2d, 1.5d, 1d,
        1d / 1.5d, 0.5d, 1d / 3d, 0.25d, 0.2d, 0.1d, 0.05d
    };
}
