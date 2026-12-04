using JJ.JewelCad.Contracts;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The measurement workspace, wired into the main view model.
///
/// <para>This is the missing half of Phase 16's measurement feature. <c>MeasurementWorkspaceViewModel</c> was complete and had a
/// view but no owner: nothing constructed it, so nothing could show it. This partial gives it the same accessor and transport
/// injection that validation and the material editor have, which is what makes the view reachable.</para>
///
/// <para>Built lazily for the same reason as the other workspaces: opening the application must not depend on a Rhino
/// connection.</para>
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private MeasurementWorkspaceViewModel? _measurementWorkspace;
    private Func<RhinoMeasurementRequest, CancellationToken, Task<RhinoMeasurementResult?>>? _measurementTransport;
    private string _measurementStatus = "No measurement has been taken in this session.";

    /// <summary>The measurement workspace, created on first use.</summary>
    public MeasurementWorkspaceViewModel MeasurementWorkspace => _measurementWorkspace ??= new MeasurementWorkspaceViewModel(
        RunMeasurementAsync, ReportMeasurementError);

    /// <summary>Whether a measurement can reach a host in this build.</summary>
    public bool IsMeasurementAvailable => _measurementTransport is not null;

    /// <summary>What the measurement workspace last did, in the user's terms.</summary>
    public string MeasurementStatus
    {
        get => _measurementStatus;
        private set => SetProperty(ref _measurementStatus, value);
    }

    /// <summary>
    /// Supplies the transport that sends a measurement request to Rhino.
    ///
    /// Null disables measuring and the workspace says so rather than appearing to work. There is no local fallback that measures
    /// a model without the engine, because such a fallback would be a figure with nothing behind it.
    /// </summary>
    public void AttachMeasurementTransport(
        Func<RhinoMeasurementRequest, CancellationToken, Task<RhinoMeasurementResult?>>? runner)
    {
        _measurementTransport = runner;

        // The workspace caches the transport it was constructed with, so re-attaching has to reach the live instance too.
        _measurementWorkspace?.AttachTransport(runner);

        RaisePropertyChanged(nameof(IsMeasurementAvailable));
        MeasurementWorkspace.MeasureSelectionCommand.RaiseCanExecuteChanged();

        MeasurementStatus = runner is null
            ? "Measurement is unavailable in this build: no Rhino transport is connected."
            : "Measurement is available. Select geometry in Rhino and measure it.";
    }

    /// <summary>
    /// A one-line description of the last measurement, for a status bar or a log.
    ///
    /// Returns a sentence rather than a count when there is nothing, because "0 measurements" reads like a failure to measure
    /// nothing rather than like no attempt having been made.
    /// </summary>
    public string DescribeLastMeasurement()
    {
        var current = MeasurementWorkspace.Current;
        if (current is null) return "No measurement has been taken in this session.";

        // The run exposes every figure in All; the workspace's own display collections are filtered views of it, and counting
        // those would under-report once a certainty filter was applied.
        var measured = current.All.Count;

        // Refusals live on the workspace, not on the run: a figure that could not be taken was never part of a result.
        var refused = MeasurementWorkspace.Refusals.Count;

        return refused == 0
            ? $"{measured} measurement(s), all of them taken, in {current.Units}."
            : $"{measured} measurement(s) and {refused} that could not be taken, in {current.Units}. " +
              "The refusals name what blocked them.";
    }

    /// <summary>
    /// The transport shim. Returns null when unavailable, which the workspace reports as an absent answer rather than as zero.
    /// </summary>
    private Task<RhinoMeasurementResult?> RunMeasurementAsync(
        RhinoMeasurementRequest request, CancellationToken cancellationToken)
    {
        if (_measurementTransport is null)
        {
            MeasurementStatus = "No Rhino transport is connected, so nothing was measured.";
            return Task.FromResult<RhinoMeasurementResult?>(null);
        }

        MeasurementStatus = "Measuring the selection…";
        return _measurementTransport(request, cancellationToken);
    }

    private void ReportMeasurementError(string code, string message) =>
        MeasurementStatus = $"{code}: {message}";
}
