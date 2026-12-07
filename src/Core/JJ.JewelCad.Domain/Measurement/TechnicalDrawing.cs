namespace JJ.JewelCad.Domain.Measurement;

/// <summary>Something wrong with a drawing that its author should see before it is issued.</summary>
public enum DrawingIssueKind
{
    /// <summary>Two views overlap on the sheet.</summary>
    ViewsOverlap = 0,

    /// <summary>A view extends beyond the printable area.</summary>
    ViewOutsideMargins = 1,

    /// <summary>A dimension whose geometry has changed since it was taken.</summary>
    StaleDimension = 2,

    /// <summary>A dimension whose geometry no longer exists.</summary>
    OrphanedDimension = 3,

    /// <summary>A view generated from a model that has since changed.</summary>
    OutdatedView = 4,

    /// <summary>Two annotations or dimensions print over each other.</summary>
    TextOverlap = 5,

    /// <summary>Text too small to read at the printed size.</summary>
    TextTooSmall = 6,

    /// <summary>A scale at which the detail the sheet exists to show cannot be seen.</summary>
    UnsuitableScale = 7,

    /// <summary>A dimension on the sheet that is not associated with any geometry.</summary>
    UnassociatedDimension = 8,

    /// <summary>The sheet has no title block fields, so it cannot be traced.</summary>
    MissingTitleBlock = 9,

    /// <summary>A section or detail view that was referenced by a callout but does not exist.</summary>
    MissingReferencedView = 10
}

/// <summary>How serious a drawing issue is.</summary>
public enum DrawingIssueSeverity
{
    /// <summary>Worth fixing, but the drawing is usable.</summary>
    Warning = 0,

    /// <summary>The drawing should not be issued in this state.</summary>
    Error = 1
}

/// <summary>A single thing wrong with a drawing.</summary>
public sealed class DrawingIssue
{
    public DrawingIssue(DrawingIssueKind kind, DrawingIssueSeverity severity, string message, string? subjectId = null)
    {
        if (!Enum.IsDefined(typeof(DrawingIssueKind), kind))
            throw new DomainValidationException("The drawing issue kind is unsupported.", nameof(kind));
        if ((message is null || string.IsNullOrWhiteSpace(message)))
            throw new DomainValidationException("A drawing issue must explain itself.", nameof(message));

        Kind = kind;
        Severity = severity;
        Message = message;
        SubjectId = subjectId;
    }

    public DrawingIssueKind Kind { get; }
    public DrawingIssueSeverity Severity { get; }
    public string Message { get; }

    /// <summary>The id of the view, dimension or annotation the issue concerns, when it concerns one.</summary>
    public string? SubjectId { get; }

    public override string ToString() => $"{Severity}: {Message}";
}

/// <summary>
/// A technical drawing: a sheet, its views, its dimensions, its annotations, and a title block.
///
/// Immutable. Every edit returns a new drawing. That is what makes a revision history possible without a journal, and it means
/// a drawing handed to a renderer or an exporter cannot be changed underneath it.
///
/// This type deliberately cannot measure or project anything. It holds what the host produced, arranged on a sheet, and it
/// validates that arrangement. Keeping projection out of the domain is what lets the whole layout be tested without Rhino.
/// </summary>
public sealed class TechnicalDrawing
{
    public const int MaximumViews = 24;
    public const int MaximumDimensions = 500;
    public const int MaximumAnnotations = 500;

    /// <summary>Text below this height is unreadable on a printed A4 or A3 sheet.</summary>
    public const double MinimumReadableTextHeightMillimeters = 1.5d;

    private readonly List<DrawingView> _views = new();
    private readonly List<Dimension> _dimensions = new();
    private readonly List<Annotation> _annotations = new();

    public TechnicalDrawing(
        string id,
        string name,
        SheetFormat format,
        SheetOrientation orientation,
        SheetMargins margins,
        TitleBlock titleBlock)
    {
        if ((id is null || string.IsNullOrWhiteSpace(id)))
            throw new DomainValidationException("A drawing must have an id.", nameof(id));
        if ((name is null || string.IsNullOrWhiteSpace(name)))
            throw new DomainValidationException("A drawing must be named.", nameof(name));

        Id = id;
        Name = name;
        Format = format ?? throw new ArgumentNullException(nameof(format));
        Orientation = orientation;
        Margins = margins ?? throw new ArgumentNullException(nameof(margins));
        TitleBlock = titleBlock ?? throw new ArgumentNullException(nameof(titleBlock));
    }

    public string Id { get; }
    public string Name { get; }
    public SheetFormat Format { get; }
    public SheetOrientation Orientation { get; }
    public SheetMargins Margins { get; }
    public TitleBlock TitleBlock { get; }

    public IReadOnlyList<DrawingView> Views => _views;
    public IReadOnlyList<Dimension> Dimensions => _dimensions;
    public IReadOnlyList<Annotation> Annotations => _annotations;

    /// <summary>The sheet width including margins.</summary>
    public double SheetWidthMillimeters => Format.WidthMillimeters(Orientation);

    /// <summary>The sheet height including margins.</summary>
    public double SheetHeightMillimeters => Format.HeightMillimeters(Orientation);

    /// <summary>The printable width after margins.</summary>
    public double PrintableWidthMillimeters => SheetWidthMillimeters - Margins.LeftMillimeters - Margins.RightMillimeters;

    /// <summary>The printable height after margins.</summary>
    public double PrintableHeightMillimeters =>
        SheetHeightMillimeters - Margins.TopMillimeters - Margins.BottomMillimeters;

    /// <summary>Adds a view, refusing a duplicate id or a count beyond the sheet limit.</summary>
    public TechnicalDrawing WithView(DrawingView view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (_views.Count >= MaximumViews)
            throw new DomainValidationException($"A drawing may have at most {MaximumViews} views.", nameof(view));
        if (_views.Any(existing => string.Equals(existing.Id, view.Id, StringComparison.Ordinal)))
            throw new DomainValidationException($"A view with the id '{view.Id}' already exists on this drawing.", nameof(view));

        var copy = Clone();
        copy._views.Add(view);
        return copy;
    }

    /// <summary>Replaces a view with the same id, refusing an id that is not present.</summary>
    public TechnicalDrawing WithViewReplaced(DrawingView view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        var index = _views.FindIndex(existing => string.Equals(existing.Id, view.Id, StringComparison.Ordinal));
        if (index < 0)
            throw new DomainValidationException($"No view with the id '{view.Id}' exists to replace.", nameof(view));

        var copy = Clone();
        copy._views[index] = view;
        return copy;
    }

    /// <summary>Removes a view. Dimensions and annotations bound to it are left in place and will be reported as orphaned.</summary>
    public TechnicalDrawing WithoutView(string viewId)
    {
        var copy = Clone();
        copy._views.RemoveAll(view => string.Equals(view.Id, viewId, StringComparison.Ordinal));
        return copy;
    }

    /// <summary>Adds a dimension, refusing a duplicate id or a count beyond the sheet limit.</summary>
    public TechnicalDrawing WithDimension(Dimension dimension)
    {
        if (dimension is null) throw new ArgumentNullException(nameof(dimension));
        if (_dimensions.Count >= MaximumDimensions)
            throw new DomainValidationException($"A drawing may have at most {MaximumDimensions} dimensions.", nameof(dimension));
        if (_dimensions.Any(existing => string.Equals(existing.Id, dimension.Id, StringComparison.Ordinal)))
            throw new DomainValidationException($"A dimension with the id '{dimension.Id}' already exists.", nameof(dimension));

        var copy = Clone();
        copy._dimensions.Add(dimension);
        return copy;
    }

    /// <summary>Replaces a dimension with the same id.</summary>
    public TechnicalDrawing WithDimensionReplaced(Dimension dimension)
    {
        if (dimension is null) throw new ArgumentNullException(nameof(dimension));
        var index = _dimensions.FindIndex(existing => string.Equals(existing.Id, dimension.Id, StringComparison.Ordinal));
        if (index < 0)
            throw new DomainValidationException($"No dimension with the id '{dimension.Id}' exists to replace.", nameof(dimension));

        var copy = Clone();
        copy._dimensions[index] = dimension;
        return copy;
    }

    /// <summary>Removes a dimension.</summary>
    public TechnicalDrawing WithoutDimension(string dimensionId)
    {
        var copy = Clone();
        copy._dimensions.RemoveAll(d => string.Equals(d.Id, dimensionId, StringComparison.Ordinal));
        return copy;
    }

    /// <summary>Adds an annotation, refusing a duplicate id or a count beyond the sheet limit.</summary>
    public TechnicalDrawing WithAnnotation(Annotation annotation)
    {
        if (annotation is null) throw new ArgumentNullException(nameof(annotation));
        if (_annotations.Count >= MaximumAnnotations)
            throw new DomainValidationException($"A drawing may have at most {MaximumAnnotations} annotations.", nameof(annotation));
        if (_annotations.Any(existing => string.Equals(existing.Id, annotation.Id, StringComparison.Ordinal)))
            throw new DomainValidationException($"An annotation with the id '{annotation.Id}' already exists.", nameof(annotation));

        var copy = Clone();
        copy._annotations.Add(annotation);
        return copy;
    }

    /// <summary>Replaces an annotation with the same id.</summary>
    public TechnicalDrawing WithAnnotationReplaced(Annotation annotation)
    {
        if (annotation is null) throw new ArgumentNullException(nameof(annotation));
        var index = _annotations.FindIndex(existing => string.Equals(existing.Id, annotation.Id, StringComparison.Ordinal));
        if (index < 0)
            throw new DomainValidationException($"No annotation with the id '{annotation.Id}' exists to replace.", nameof(annotation));

        var copy = Clone();
        copy._annotations[index] = annotation;
        return copy;
    }

    /// <summary>Removes an annotation. Deleting an annotation never deletes the geometry it pointed at.</summary>
    public TechnicalDrawing WithoutAnnotation(string annotationId)
    {
        var copy = Clone();
        copy._annotations.RemoveAll(a => string.Equals(a.Id, annotationId, StringComparison.Ordinal));
        return copy;
    }

    /// <summary>The same drawing with a new title block, for issuing a revision.</summary>
    public TechnicalDrawing WithTitleBlock(TitleBlock titleBlock)
    {
        if (titleBlock is null) throw new ArgumentNullException(nameof(titleBlock));

        var copy = new TechnicalDrawing(Id, Name, Format, Orientation, Margins, titleBlock);
        copy._views.AddRange(_views);
        copy._dimensions.AddRange(_dimensions);
        copy._annotations.AddRange(_annotations);
        return copy;
    }

    /// <summary>
    /// Marks every view whose source revision differs from the one supplied as outdated.
    ///
    /// Called when the document revision advances. A view with no recorded revision is left alone rather than guessed at: it
    /// was generated by an earlier build of the application that did not record one, and marking it outdated on a guess would
    /// be a false alarm.
    /// </summary>
    public TechnicalDrawing MarkViewsOutdatedAt(string documentRevision)
    {
        if ((documentRevision is null || string.IsNullOrWhiteSpace(documentRevision))) return this;

        var copy = Clone();
        for (var i = 0; i < copy._views.Count; i++)
        {
            var view = copy._views[i];
            if (view.SourceRevision is null) continue;
            if (!string.Equals(view.SourceRevision, documentRevision, StringComparison.Ordinal))
                copy._views[i] = view.MarkOutdated();
        }

        return copy;
    }

    /// <summary>
    /// Everything wrong with this drawing, in the order a user should fix it.
    ///
    /// This is the drawing's own quality gate. It is not a substitute for a human reading the sheet — it cannot see that a
    /// dimension was put in the wrong place — but it catches the mechanical faults that make a sheet unusable, and it catches
    /// the one thing a human reader cannot: a view or dimension that has silently gone stale.
    /// </summary>
    public IReadOnlyList<DrawingIssue> Validate()
    {
        var issues = new List<DrawingIssue>();

        ValidateViews(issues);
        ValidateDimensions(issues);
        ValidateAnnotations(issues);
        ValidateTextOverlaps(issues);
        ValidateReferencedViews(issues);

        if ((TitleBlock.DrawingNumber is null || string.IsNullOrWhiteSpace(TitleBlock.DrawingNumber)) || string.IsNullOrWhiteSpace(TitleBlock.Revision))
        {
            issues.Add(new DrawingIssue(
                DrawingIssueKind.MissingTitleBlock, DrawingIssueSeverity.Error,
                "The drawing has no drawing number or revision, so it cannot be identified or traced."));
        }

        // Errors first, then warnings, so the list reads in the order it must be acted on.
        return issues
            .OrderByDescending(issue => issue.Severity)
            .ThenBy(issue => issue.Kind)
            .ToList();
    }

    private void ValidateViews(List<DrawingIssue> issues)
    {
        if (_views.Count == 0)
        {
            issues.Add(new DrawingIssue(
                DrawingIssueKind.MissingReferencedView, DrawingIssueSeverity.Error,
                "The drawing has no views, so there is nothing on it."));
            return;
        }

        foreach (var view in _views)
        {
            if (view.Freshness == ViewFreshness.Outdated)
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.OutdatedView, DrawingIssueSeverity.Warning,
                    $"The {Describe(view)} was generated from an earlier revision of the model and no longer depicts it.",
                    view.Id));
            }
            else if (view.Freshness == ViewFreshness.Orphaned)
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.OutdatedView, DrawingIssueSeverity.Error,
                    $"The {Describe(view)} was generated from geometry that no longer exists.",
                    view.Id));
            }

            // A view must sit inside the printable area, or it will be clipped by the printer or hang off the page.
            if (view.OriginXMillimeters < Margins.LeftMillimeters
                || view.OriginYMillimeters < Margins.BottomMillimeters
                || view.RightMillimeters > SheetWidthMillimeters - Margins.RightMillimeters
                || view.TopMillimeters > SheetHeightMillimeters - Margins.TopMillimeters)
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.ViewOutsideMargins, DrawingIssueSeverity.Error,
                    $"The {Describe(view)} extends outside the printable area of the sheet.",
                    view.Id));
            }
        }

        for (var i = 0; i < _views.Count; i++)
        {
            for (var j = i + 1; j < _views.Count; j++)
            {
                if (_views[i].Overlaps(_views[j]))
                {
                    issues.Add(new DrawingIssue(
                        DrawingIssueKind.ViewsOverlap, DrawingIssueSeverity.Error,
                        $"The {Describe(_views[i])} and the {Describe(_views[j])} overlap on the sheet.",
                        _views[i].Id));
                }
            }
        }
    }

    private void ValidateDimensions(List<DrawingIssue> issues)
    {
        foreach (var dimension in _dimensions)
        {
            if (dimension.Association == DimensionAssociation.Stale)
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.StaleDimension, DrawingIssueSeverity.Warning,
                    $"Dimension {dimension.Id} ({dimension.Text}) was taken before the geometry changed.",
                    dimension.Id));
            }
            else if (dimension.Association == DimensionAssociation.Orphaned)
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.OrphanedDimension, DrawingIssueSeverity.Error,
                    $"Dimension {dimension.Id} ({dimension.Text}) refers to geometry that no longer exists.",
                    dimension.Id));
            }
            else if (dimension.Association == DimensionAssociation.Manual && dimension.Measurement.Source.IsBoundToObject)
            {
                // A manual dimension that claims an object source is contradictory: it says "typed by the user" and "measured
                // on this object" at once. One of the two is wrong, and a reader cannot tell which.
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.UnassociatedDimension, DrawingIssueSeverity.Warning,
                    $"Dimension {dimension.Id} is recorded as entered by hand but names a source object.",
                    dimension.Id));
            }

            if (dimension.Style.TextHeightMillimeters < MinimumReadableTextHeightMillimeters)
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.TextTooSmall, DrawingIssueSeverity.Warning,
                    $"Dimension {dimension.Id} uses {dimension.Style.TextHeightMillimeters:0.##} mm text, below the " +
                    $"{MinimumReadableTextHeightMillimeters:0.##} mm that reads reliably in print.",
                    dimension.Id));
            }
        }
    }

    private void ValidateAnnotations(List<DrawingIssue> issues)
    {
        foreach (var annotation in _annotations)
            if (annotation.TextHeightMillimeters < MinimumReadableTextHeightMillimeters)
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.TextTooSmall, DrawingIssueSeverity.Warning,
                    $"Annotation {annotation.Id} uses {annotation.TextHeightMillimeters:0.##} mm text, below the " +
                    $"{MinimumReadableTextHeightMillimeters:0.##} mm that reads reliably in print.",
                    annotation.Id));
            }
    }

    /// <summary>
    /// Reports dimension texts that print over each other.
    ///
    /// The estimate uses a conservative character-width factor. A false alarm costs a glance; a missed collision means a
    /// workshop reads a dimension that says 16.30 when it says 10.30, so erring toward warning is the right bias. Only
    /// dimensions are checked here — annotations intentionally sit near the features they describe, and flagging every one
    /// next to a dimension would bury the real collisions.
    /// </summary>
    private void ValidateTextOverlaps(List<DrawingIssue> issues)
    {
        for (var i = 0; i < _dimensions.Count; i++)
        {
            for (var j = i + 1; j < _dimensions.Count; j++)
            {
                var first = _dimensions[i];
                var second = _dimensions[j];
                var halfWidth = (EstimateWidth(first) + EstimateWidth(second)) / 2d;
                var halfHeight = (first.Style.TextHeightMillimeters + second.Style.TextHeightMillimeters) / 2d;

                var dx = Math.Abs(first.Placement.TextXMillimeters - second.Placement.TextXMillimeters);
                var dy = Math.Abs(first.Placement.TextYMillimeters - second.Placement.TextYMillimeters);

                if (dx < halfWidth && dy < halfHeight)
                {
                    issues.Add(new DrawingIssue(
                        DrawingIssueKind.TextOverlap, DrawingIssueSeverity.Warning,
                        $"Dimensions {first.Id} and {second.Id} print over each other: they are {dx:0.#} mm apart and " +
                        $"need {halfWidth:0.#} mm.",
                        first.Id));
                }
            }
        }
    }

    /// <summary>
    /// Checks that a section or detail callout names a view that exists.
    ///
    /// A callout pointing at "DETAIL B" with no DETAIL B on the sheet is the kind of error that survives review because it
    /// looks like a normal callout.
    /// </summary>
    private void ValidateReferencedViews(List<DrawingIssue> issues)
    {
        foreach (var annotation in _annotations)
        {
            if (annotation.Kind is not (AnnotationKind.SectionIndicator or AnnotationKind.DetailCallout)) continue;

            // A section indicator labels the cut it belongs to; a detail callout names the view it points to. Only the latter
            // must resolve, and it resolves through the linked id.
            if (annotation.Kind == AnnotationKind.DetailCallout && annotation.LinkedId is not null
                && !_views.Any(view => string.Equals(view.Id, annotation.LinkedId, StringComparison.Ordinal)))
            {
                issues.Add(new DrawingIssue(
                    DrawingIssueKind.MissingReferencedView, DrawingIssueSeverity.Error,
                    $"The detail callout {annotation.Id} points at view '{annotation.LinkedId}', which is not on this drawing.",
                    annotation.Id));
            }
        }
    }

    private static double EstimateWidth(Dimension dimension) =>
        dimension.Text.Length * dimension.Style.TextHeightMillimeters * 0.6d;

    private static string Describe(DrawingView view)
    {
        var name = view.Direction switch
        {
            DrawingViewDirection.Front => "front view",
            DrawingViewDirection.Back => "back view",
            DrawingViewDirection.Top => "top view",
            DrawingViewDirection.Bottom => "bottom view",
            DrawingViewDirection.Left => "left view",
            DrawingViewDirection.Right => "right view",
            DrawingViewDirection.Isometric => "isometric view",
            DrawingViewDirection.Section => "section view",
            DrawingViewDirection.Detail => "detail view",
            _ => "view"
        };

        return view.Label is null ? $"{name} ({view.Id})" : $"{name} {view.Label} ({view.Id})";
    }

    private TechnicalDrawing Clone()
    {
        var copy = new TechnicalDrawing(Id, Name, Format, Orientation, Margins, TitleBlock);
        copy._views.AddRange(_views);
        copy._dimensions.AddRange(_dimensions);
        copy._annotations.AddRange(_annotations);
        return copy;
    }
}
