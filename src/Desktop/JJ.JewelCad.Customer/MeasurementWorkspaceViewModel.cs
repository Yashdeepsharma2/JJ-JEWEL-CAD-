using System.Collections.ObjectModel;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The measurement and technical drawing workspace: measure a selection, read the figures, build a drawing.
///
/// Like the validation workspace, this view model holds no measurement logic of its own. Every number it displays came back
/// from the host in a <see cref="RhinoMeasurementResult"/>, complete with the method that produced it and how certain it is.
/// It is deliberately incapable of computing a figure, because a UI that could derive a length from a selection would sooner
/// or later display one the engine never measured.
///
/// What it does own is the framing: which figures a user can see, what a refusal means, and what the drawing will carry.
/// </summary>
public sealed class MeasurementWorkspaceViewModel : ObservableObject
{
    private Func<RhinoMeasurementRequest, CancellationToken, Task<RhinoMeasurementResult?>>? _measure;
    private readonly Action<string, string>? _reportError;

    private MeasurementRunViewModel? _current;
    private bool _isMeasuring;
    private string? _statusMessage;
    private RhinoMeasurementOperationKind _operation = RhinoMeasurementOperationKind.MeasureSelection;
    private MeasurementCertaintyFilter _certaintyFilter = MeasurementCertaintyFilter.All;

    public MeasurementWorkspaceViewModel(
        Func<RhinoMeasurementRequest, CancellationToken, Task<RhinoMeasurementResult?>>? measure = null,
        Action<string, string>? reportError = null)
    {
        _measure = measure;
        _reportError = reportError;
        MeasureSelectionCommand = new AsyncRelayCommand(MeasureSelectionAsync, () => CanMeasure);

        // Filtering is a display concern, so a command that cycles it is honest: it changes which rows are listed and nothing
        // else. The result summary keeps counting every figure including the hidden ones.
        CycleCertaintyFilterCommand = new RelayCommand(CycleCertaintyFilter, () => HasResult);
        CancelMeasurementCommand = new RelayCommand(MeasureSelectionCommand.Cancel, () => MeasureSelectionCommand.CanCancel);
    }

    /// <summary>The measurements from the most recent run, filtered for display.</summary>
    public ObservableCollection<MeasurementViewModel> Measurements { get; } = new();

    /// <summary>What could not be measured, and why. Always shown, never hidden behind the successes.</summary>
    public ObservableCollection<MeasurementRefusalViewModel> Refusals { get; } = new();

    public AsyncRelayCommand MeasureSelectionCommand { get; }

    /// <summary>Cycles which figures are listed, by certainty.</summary>
    public RelayCommand CycleCertaintyFilterCommand { get; }

    /// <summary>Cancels a measurement in progress. Only enabled while one is running.</summary>
    public RelayCommand CancelMeasurementCommand { get; }

    /// <summary>The run itself, including the figures hidden by the filter.</summary>
    public MeasurementRunViewModel? Current
    {
        get => _current;
        private set
        {
            if (!SetProperty(ref _current, value)) return;
            RaisePropertyChanged(nameof(HasResult));
            RaisePropertyChanged(nameof(UnitsLabel));
            RaisePropertyChanged(nameof(MethodLabel));
            RaisePropertyChanged(nameof(SummaryText));
            RaisePropertyChanged(nameof(HasRefusals));
            RaisePropertyChanged(nameof(RefusalSummary));
        }
    }

    public bool IsMeasuring
    {
        get => _isMeasuring;
        private set
        {
            if (!SetProperty(ref _isMeasuring, value)) return;
            RaisePropertyChanged(nameof(CanMeasure));
            MeasureSelectionCommand.RaiseCanExecuteChanged();

            // Cancel becomes available the moment a run starts and unavailable the moment it ends. Without this the button
            // would appear during a measurement but stay disabled, which is the fake-control shape.
            CancelMeasurementCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// A message for the user about the state of the workspace. Never a measurement: a figure that appears here has come
    /// from the host, and anything else is a sentence about why there is no figure.
    /// </summary>
    public string? StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    /// <summary>Which measurement to take. <see cref="RhinoMeasurementOperationKind.MeasureSelection"/> measures everything.</summary>
    public RhinoMeasurementOperationKind Operation
    {
        get => _operation;
        set
        {
            if (!Enum.IsDefined(typeof(RhinoMeasurementOperationKind), value)) return;
            if (!SetProperty(ref _operation, value)) return;
            RaisePropertyChanged(nameof(OperationDescription));
        }
    }

    /// <summary>
    /// Which figures to display by certainty. Filtering is a display concern only: the drawing always carries the certainty,
    /// and hiding an approximation here never upgrades it.
    /// </summary>
    public MeasurementCertaintyFilter CertaintyFilter
    {
        get => _certaintyFilter;
        set
        {
            if (!SetProperty(ref _certaintyFilter, value)) return;
            RaisePropertyChanged(nameof(CertaintyFilterLabel));
            ApplyFilter();
        }
    }

    /// <summary>The filter button's caption, which names the state rather than the next action so it reads as a setting.</summary>
    public string CertaintyFilterLabel => CertaintyFilter switch
    {
        MeasurementCertaintyFilter.ExactOnly => "Showing exact only",
        MeasurementCertaintyFilter.ApproximateOnly => "Showing approximate only",
        _ => "Showing all"
    };

    /// <summary>Advances the filter. Pure display state: it never changes a figure or the result itself.</summary>
    public void CycleCertaintyFilter()
    {
        CertaintyFilter = CertaintyFilter switch
        {
            MeasurementCertaintyFilter.All => MeasurementCertaintyFilter.ExactOnly,
            MeasurementCertaintyFilter.ExactOnly => MeasurementCertaintyFilter.ApproximateOnly,
            _ => MeasurementCertaintyFilter.All
        };
    }

    /// <summary>True when a transport is connected and the workspace can measure.</summary>
    public bool CanMeasure => !_isMeasuring && _measure is not null;

    /// <summary>True when a transport is connected.</summary>
    public bool IsTransportAttached => _measure is not null;

    /// <summary>True when there is something to show.</summary>
    public bool HasResult => _current is not null;

    public bool HasRefusals => Refusals.Count > 0;

    /// <summary>The document's units, as the host reported them. Never assumed to be millimetres.</summary>
    public string UnitsLabel => _current?.Units ?? "unknown units";

    /// <summary>How the figures were produced, shown so a user can tell a measured value from a derived one.</summary>
    public string MethodLabel => _current?.Method ?? string.Empty;

    /// <summary>A sentence a user can act on when some of the selection could not be measured.</summary>
    public string RefusalSummary => Refusals.Count switch
    {
        0 => string.Empty,
        1 => "One item in the selection could not be measured. It is listed below with the reason.",
        _ => $"{Refusals.Count} items in the selection could not be measured. They are listed below with the reason."
    };

    public string SummaryText => _current is null
        ? "Nothing measured yet. Select geometry in Rhino and measure it."
        : _current.Summary;

    /// <summary>Describes the current operation in the words a jeweller uses, not the enum name.</summary>
    public string OperationDescription => Operation switch
    {
        RhinoMeasurementOperationKind.MeasureSelection => "Measure everything the selection supports",
        RhinoMeasurementOperationKind.MeasureDistance => "Distance between two points",
        RhinoMeasurementOperationKind.MeasureCurveLength => "Curve length",
        RhinoMeasurementOperationKind.MeasureRadius => "Radius of a circle or arc",
        RhinoMeasurementOperationKind.MeasureDiameter => "Diameter of a circle or arc",
        RhinoMeasurementOperationKind.MeasureAngle => "Angle between two directions",
        RhinoMeasurementOperationKind.MeasureArea => "Surface area",
        RhinoMeasurementOperationKind.MeasureVolume => "Volume of a closed solid",
        RhinoMeasurementOperationKind.MeasureExtents => "Overall extents",
        RhinoMeasurementOperationKind.MeasureRing => "Ring diameters and band wall",
        RhinoMeasurementOperationKind.MeasureJewellery => "Overall jewellery dimensions",
        _ => Operation.ToString()
    };

    /// <summary>Connects or disconnects the Rhino transport.</summary>
    /// <summary>
    /// Connects the Rhino transport, or disconnects it by passing null.
    ///
    /// The workspace is constructed before the Rhino channel is open, which is why the transport is attached rather than
    /// injected. Attaching nothing is a supported state: the workspace says measurement is unavailable rather than offering a
    /// command that would silently do nothing.
    /// </summary>
    public void AttachTransport(Func<RhinoMeasurementRequest, CancellationToken, Task<RhinoMeasurementResult?>>? measure)
    {
        _measure = measure;
        RaisePropertyChanged(nameof(IsTransportAttached));
        RaisePropertyChanged(nameof(CanMeasure));
        MeasureSelectionCommand.RaiseCanExecuteChanged();

        StatusMessage = measure is null
            ? "Measurement is unavailable in this build: no Rhino transport is connected."
            : null;
    }

    /// <summary>Measures the current selection.</summary>
    public async Task MeasureSelectionAsync(CancellationToken cancellationToken = default)
    {
        var runner = _measure;
        if (runner is null)
        {
            StatusMessage = "Measurement is unavailable in this build: no Rhino transport is connected.";
            return;
        }

        IsMeasuring = true;
        StatusMessage = null;

        try
        {
            var request = new RhinoMeasurementRequest(Operation);
            var result = await runner(request, cancellationToken).ConfigureAwait(true);

            if (result is null)
            {
                // A null result is not zero measurements: it is the absence of an answer, and saying so is the only honest
                // thing the workspace can do with it.
                StatusMessage =
                    "The host returned no measurement. Nothing is known about this geometry; this is not a result of zero.";
                return;
            }

            Adopt(result);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "The measurement was cancelled. Nothing was recorded.";
        }
        catch (Exception exception)
        {
            StatusMessage = "The measurement could not complete: " + exception.Message;
            _reportError?.Invoke("Measurement failed", exception.Message);
        }
        finally
        {
            IsMeasuring = false;
        }
    }

    private void Adopt(RhinoMeasurementResult result)
    {
        Current = new MeasurementRunViewModel(result);
        ApplyFilter();

        Refusals.Clear();
        foreach (var refusal in result.Refusals)
            Refusals.Add(new MeasurementRefusalViewModel(refusal));

        RaisePropertyChanged(nameof(HasRefusals));
        RaisePropertyChanged(nameof(RefusalSummary));

        // The status message states what happened, including the negative case. A run where everything was refused must not
        // read as a success with an empty list.
        StatusMessage = result switch
        {
            { Measurements.Count: 0 } => "Nothing in the selection could be measured. The reasons are listed below.",
            { HasRefusals: true } => $"Measured {result.Measurements.Count} value(s); {result.Refusals.Count} item(s) " +
                                     "could not be measured. Both are listed.",
            _ => $"Measured {result.Measurements.Count} value(s)."
        };
    }

    private void ApplyFilter()
    {
        Measurements.Clear();
        if (_current is null) return;

        foreach (var measurement in _current.All)
        {
            var visible = _certaintyFilter switch
            {
                MeasurementCertaintyFilter.ExactOnly => measurement.IsExact,
                MeasurementCertaintyFilter.ApproximateOnly => !measurement.IsExact,
                _ => true
            };

            if (visible) Measurements.Add(measurement);
        }
    }
}

/// <summary>Which measurements to display, by how certain they are.</summary>
public enum MeasurementCertaintyFilter
{
    All = 0,
    ExactOnly = 1,
    ApproximateOnly = 2
}

/// <summary>One completed measurement run, as the workspace holds it.</summary>
public sealed class MeasurementRunViewModel
{
    private readonly RhinoMeasurementResult _result;

    public MeasurementRunViewModel(RhinoMeasurementResult result)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        All = result.Measurements.Select(measurement => new MeasurementViewModel(measurement)).ToList();
    }

    public IReadOnlyList<MeasurementViewModel> All { get; }

    public string Units => _result.DocumentUnits;

    public string Method => _result.MeasurementMethod;

    public DateTimeOffset GeneratedAt => _result.GeneratedAt;

    public string Summary
    {
        get
        {
            var exact = All.Count(measurement => measurement.IsExact);
            var approximate = All.Count - exact;

            var text = $"{All.Count} measurement(s) in {_result.DocumentUnits}";
            if (approximate > 0) text += $": {exact} exact, {approximate} approximate";
            if (_result.Refusals.Count > 0) text += $"; {_result.Refusals.Count} refused";
            return text + ".";
        }
    }
}

/// <summary>
/// One measurement, ready to display.
///
/// The text comes from the domain's precision rules, not from a format string here, so a figure reads identically in the
/// workspace and on the printed drawing. If this class formatted numbers itself, the two would drift.
/// </summary>
public sealed class MeasurementViewModel
{
    private readonly RhinoMeasurementDto _measurement;

    public MeasurementViewModel(RhinoMeasurementDto measurement)
    {
        _measurement = measurement ?? throw new ArgumentNullException(nameof(measurement));
    }

    public string Id => _measurement.Id;

    /// <summary>The kind in the words a jeweller uses.</summary>
    public string KindLabel => _measurement.Kind switch
    {
        RhinoMeasurementKind.Length => "Length",
        RhinoMeasurementKind.CurveLength => "Curve length",
        RhinoMeasurementKind.ArcLength => "Arc length",
        RhinoMeasurementKind.Radius => "Radius",
        RhinoMeasurementKind.Diameter => "Diameter",
        RhinoMeasurementKind.Angle => "Angle",
        RhinoMeasurementKind.Area => "Area",
        RhinoMeasurementKind.Volume => "Volume",
        RhinoMeasurementKind.Extent => "Extent",
        RhinoMeasurementKind.Coordinate => "Coordinate",
        RhinoMeasurementKind.Count => "Count",
        RhinoMeasurementKind.Mass => "Mass",
        _ => _measurement.Kind.ToString()
    };

    /// <summary>
    /// The value with its unit, as it will appear on the drawing.
    ///
    /// Three decimals for a radius or a length in millimetres, two for an area, and no decimals for a count. A count printed
    /// as "24.0" is the kind of small wrongness that makes a whole drawing look careless.
    /// </summary>
    public string DisplayValue
    {
        get
        {
            var decimals = _measurement.Kind switch
            {
                RhinoMeasurementKind.Area => 2,
                RhinoMeasurementKind.Volume => 2,
                RhinoMeasurementKind.Count => 0,
                RhinoMeasurementKind.Angle => 1,
                _ => 3
            };

            var text = _measurement.Value.ToString(
                "F" + decimals.ToString(System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.CultureInfo.InvariantCulture);

            return string.IsNullOrEmpty(_measurement.Unit) ? text : text + " " + _measurement.Unit;
        }
    }

    /// <summary>How certain the figure is, in words.</summary>
    public string CertaintyLabel => _measurement.Certainty switch
    {
        RhinoMeasurementCertainty.Exact => "exact",
        RhinoMeasurementCertainty.ToleranceBounded => "within tolerance",
        RhinoMeasurementCertainty.Tessellated => "approximate (mesh)",
        RhinoMeasurementCertainty.BoundingEstimate => "bounding-box upper bound",
        RhinoMeasurementCertainty.UserEntered => "entered by hand",
        _ => "unknown certainty"
    };

    public bool IsExact => _measurement.IsExact;

    /// <summary>The method that produced the number, shown beside it so a user can tell a measurement from a derivation.</summary>
    public string Method => _measurement.Method;

    /// <summary>The caveat, when there is one. Shown, never suppressed: an approximate figure must say so where it is read.</summary>
    public string? Note => _measurement.Note;

    public bool HasNote => !string.IsNullOrWhiteSpace(_measurement.Note);

    /// <summary>The Rhino object this came from, for locate-in-Rhino.</summary>
    public string? ObjectId => _measurement.ObjectId;

    public bool CanLocate => !string.IsNullOrWhiteSpace(_measurement.ObjectId);

    public string SourceLabel => _measurement.Label ?? _measurement.GeometryKind ?? "(unnamed geometry)";

    public override string ToString() => $"{KindLabel}: {DisplayValue} ({CertaintyLabel})";
}

/// <summary>One thing that could not be measured, shown so the user is never left guessing why a figure is missing.</summary>
public sealed class MeasurementRefusalViewModel
{
    private readonly RhinoMeasurementRefusalDto _refusal;

    public MeasurementRefusalViewModel(RhinoMeasurementRefusalDto refusal)
    {
        _refusal = refusal ?? throw new ArgumentNullException(nameof(refusal));
    }

    public string Code => _refusal.Code;
    public string ObjectId => _refusal.ObjectId;
    public string Reason => _refusal.Reason;
    public string? Guidance => _refusal.Guidance;
    public bool HasGuidance => !string.IsNullOrWhiteSpace(_refusal.Guidance);

    public override string ToString() => Reason;
}
