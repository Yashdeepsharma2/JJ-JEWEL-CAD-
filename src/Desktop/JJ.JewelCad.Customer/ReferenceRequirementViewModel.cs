using JJ.JewelCad.Domain.Briefs;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

public sealed class ReferenceRequirementViewModel : ObservableObject
{
    private string _text;
    private string _referenceId = string.Empty;
    private bool _reviewed;
    private readonly ReferenceRegion? _reportedRegion;
    private readonly double? _reportedConfidence;
    private readonly string? _originalReferenceId;
    public ReferenceRequirementViewModel(string text, ReferenceClaimKind kind, string providerId, string modelId)
    { _text = text; OriginalText = text; Kind = kind; ProviderId = providerId; ModelId = modelId; Id = Guid.NewGuid().ToString("N"); }
    public ReferenceRequirementViewModel(ReferenceRequirement finding, string providerId, string modelId)
        : this(finding.Text, finding.Kind, providerId, modelId)
    { _referenceId = finding.ReferenceId ?? string.Empty; _originalReferenceId = finding.ReferenceId; _reportedRegion = finding.Region; _reportedConfidence = finding.ReportedConfidence; }
    public string RegionDescription => _reportedRegion is null || ReferenceId != _originalReferenceId ? "Region unknown/unlinked; pixels have no physical scale." : FormattableString.Invariant($"Provider region: x={_reportedRegion.X:0.###}, y={_reportedRegion.Y:0.###}, w={_reportedRegion.Width:0.###}, h={_reportedRegion.Height:0.###} (normalized, unverified)");
    public string Id { get; }
    public string OriginalText { get; }
    public ReferenceClaimKind Kind { get; }
    public string ProviderId { get; }
    public string ModelId { get; }
    public string Attribution => $"{Kind} · {ProviderId}/{ModelId} · " + (_reportedConfidence is double confidence && Text == OriginalText ? FormattableString.Invariant($"provider-reported confidence {confidence:0.###} (uncalibrated)") : "confidence unknown/not applicable to edited text") + "; review is not verification";
    public string Text { get => _text; set { if (value is null || value.Length > 1000) return; if (SetProperty(ref _text, value)) { UserReviewed = false; RaisePropertyChanged(nameof(Attribution)); } } }
    public string ReferenceId { get => _referenceId; set { if (value is null || value.Length > 40) return; if (SetProperty(ref _referenceId, value)) { UserReviewed = false; RaisePropertyChanged(nameof(RegionDescription)); } } }
    public bool UserReviewed { get => _reviewed; set => SetProperty(ref _reviewed, value); }
    public ReferenceRequirement Snapshot(IReadOnlyCollection<string> knownIds)
    {
        var item = new ReferenceRequirement(Id, Text, Kind, string.IsNullOrWhiteSpace(ReferenceId) ? null : ReferenceId, ReferenceId == _originalReferenceId ? _reportedRegion : null, Text == OriginalText ? _reportedConfidence : null, UserReviewed);
        item.Validate(knownIds); return item;
    }
}
