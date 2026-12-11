using JJ.JewelCad.Application.Planning;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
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
