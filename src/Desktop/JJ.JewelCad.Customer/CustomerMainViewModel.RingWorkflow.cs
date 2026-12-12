using JJ.JewelCad.Application.Planning;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
    private JJ.JewelCad.Domain.RingStudio.RingSizeStandard? _ringSizeStandard;
    private string? _selectedRingSizeLabel;
    private string _ringSizeTableNotice = "No size convention inferred. Enter an explicit diameter or load your sourced discrete size table.";
    public IReadOnlyList<string> RingSizeLabels => _ringSizeStandard?.SizeLabels ?? Array.Empty<string>();
    public string RingSizeTableNotice { get => _ringSizeTableNotice; private set => SetProperty(ref _ringSizeTableNotice, value); }
    public string? SelectedRingSizeLabel
    {
        get => _selectedRingSizeLabel;
        set { if (SetProperty(ref _selectedRingSizeLabel, value)) { InvalidateRingWorkflow(); ApplyRingSizeLabelCommand?.RaiseCanExecuteChanged(); } }
    }
    public AsyncRelayCommand LoadRingSizeTableCommand { get; private set; } = null!;
    public RelayCommand ApplyRingSizeLabelCommand { get; private set; } = null!;
    private void InitializeRingSizeReview()
    {
        LoadRingSizeTableCommand = new AsyncRelayCommand(LoadRingSizeTableAsync, () => IsPlanningInputEnabled);
        LoadRingSizeTableCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Size table refused. Supply schema1, ID, source and discrete diametersMm; no inferred size equivalence or extrapolation.");
        ApplyRingSizeLabelCommand = new RelayCommand(() =>
        {
            var table = _ringSizeStandard ?? throw new InvalidOperationException("Load a sourced size table.");
            var label = SelectedRingSizeLabel ?? throw new InvalidOperationException("Select an exact size label.");
            RingInnerDiameterMm = table.Diameter(label).Millimeters.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            RingDimensionSource = $"Inner diameter only: supplied table {table.Id}, label {label}; {table.Source}. Width/thickness/taper require their own source; review before construction.";
            Status = "Exact supplied size-table diameter copied, not rounded or interpolated. No CAD change; review all other dimensions/source and approve again.";
        }, () => IsPlanningInputEnabled && _ringSizeStandard is not null && SelectedRingSizeLabel is not null);
    }
    private async Task LoadRingSizeTableAsync(CancellationToken token)
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Title = "Load your sourced discrete ring diameter table", Filter = "Ring size table JSON (*.json)|*.json", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        var bytes = await ReadLocalAssetAsync(picker.FileName, JJ.JewelCad.Infrastructure.Files.RingSizeStandardFile.MaximumBytes, token).ConfigureAwait(true);
        var table = JJ.JewelCad.Infrastructure.Files.RingSizeStandardFile.Read(bytes);
        token.ThrowIfCancellationRequested();
        _ringSizeStandard = table;
        SelectedRingSizeLabel = null;
        RaisePropertyChanged(nameof(RingSizeLabels));
        RingSizeTableNotice = $"Supplied convention {table.Id}; {table.SizeLabels.Count} discrete labels. Source: {table.Source}. User-supplied assertions, not independently verified standard or universal fit.";
        InvalidateRingWorkflow();
    }
    private string _ringDimensionSource = string.Empty;
    private string _ringWorkflowReview = "Enter sourced dimensions; review native shank stages before mutation. No head/basket/shoulder connection or manufacturing approval implied.";
    private bool _ringWorkflowReviewed;
    private bool _ringWorkflowReady;
    private string? _ringWorkflowDocumentId;
    private string? _ringWorkflowRevision;
    public string RingDimensionSource { get => _ringDimensionSource; set { if (SetProperty(ref _ringDimensionSource, value ?? string.Empty)) InvalidateRingWorkflow(); } }
    public string RingWorkflowReviewText { get => _ringWorkflowReview; private set => SetProperty(ref _ringWorkflowReview, value); }
    public bool RingWorkflowReviewed
    {
        get => _ringWorkflowReviewed;
        set
        {
            if (value && !_ringWorkflowReady) return;
            if (SetProperty(ref _ringWorkflowReviewed, value)) { CreateRingBandCommand?.RaiseCanExecuteChanged(); RegenerateRingBandCommand?.RaiseCanExecuteChanged(); }
        }
    }
    public AsyncRelayCommand ReviewRingWorkflowCommand { get; private set; } = null!;
    private void InvalidateRingWorkflow()
    {
        _ringWorkflowReady = false; RingWorkflowReviewed = false;
        RingWorkflowReviewText = "Ring inputs changed. Review dimensions/source, profile and active document context again; no automatic defaults or unit inference.";
        ReviewRingWorkflowCommand?.RaiseCanExecuteChanged();
    }
    private async Task ReviewRingWorkflowAsync(CancellationToken token)
    {
        InvalidateRingWorkflow();
        var document = await _documents.GetActiveDocumentAsync(token).ConfigureAwait(true) ?? throw new InvalidOperationException("Open a Rhino document.");
        if (!document.AbsoluteTolerance.HasValue) throw new InvalidOperationException("Known active document tolerance required.");
        var unit = document.Units switch { "Millimeters" => LengthUnit.Millimeters, "Centimeters" => LengthUnit.Centimeters, "Meters" => LengthUnit.Meters, "Inches" => LengthUnit.Inches, "Feet" => LengthUnit.Feet, _ => throw new InvalidOperationException("Known supported document units required.") };
        if (!TryBuildRingParameters(out var parameters, out var error) || parameters is null) throw new DomainValidationException(error ?? "Ring parameters invalid.");
        var review = RingConstructionPlanner.Review(parameters, new ModellingPrecision(Length.From(document.AbsoluteTolerance.Value, unit), 6, unit), RingDimensionSource, true, false, false);
        RingWorkflowReviewText = review.Strategy + "\nDimension source (user assertion, not independently verified): " + review.DimensionSource + "\n" +
            string.Join("\n", review.Stages.Select(s => s.Id + " ← [" + string.Join(",", s.DependsOn) + "]: " + s.ExpectedOutput + "\nCheck: " + s.Validation)) + "\n" +
            string.Join("\n", review.Blockers.Select(b => "BLOCKED: " + b));
        _ringWorkflowDocumentId = document.DocumentId; _ringWorkflowRevision = document.Revision;
        _ringWorkflowReady = review.Blockers.Count == 0;
    }
}
