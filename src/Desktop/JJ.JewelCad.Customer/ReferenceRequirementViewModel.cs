using JJ.JewelCad.Domain.Briefs;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

public sealed class ReferenceRequirementViewModel : ObservableObject
{
    private string _text;
    private string _referenceId = string.Empty;
    private bool _reviewed;
    public ReferenceRequirementViewModel(string text, ReferenceClaimKind kind, string providerId, string modelId)
    { _text = text; OriginalText = text; Kind = kind; ProviderId = providerId; ModelId = modelId; Id = Guid.NewGuid().ToString("N"); }
    public string Id { get; }
    public string OriginalText { get; }
    public ReferenceClaimKind Kind { get; }
    public string ProviderId { get; }
    public string ModelId { get; }
    public string Attribution => $"{Kind} · {ProviderId}/{ModelId} · confidence unknown (not supplied); review is not verification";
    public string Text { get => _text; set { if (value is null || value.Length > 1000) return; if (SetProperty(ref _text, value)) UserReviewed = false; } }
    public string ReferenceId { get => _referenceId; set { if (value is null || value.Length > 40) return; if (SetProperty(ref _referenceId, value)) UserReviewed = false; } }
    public bool UserReviewed { get => _reviewed; set => SetProperty(ref _reviewed, value); }
    public ReferenceRequirement Snapshot(IReadOnlyCollection<string> knownIds)
    {
        var item = new ReferenceRequirement(Id, Text, Kind, string.IsNullOrWhiteSpace(ReferenceId) ? null : ReferenceId, null, null, UserReviewed);
        item.Validate(knownIds); return item;
    }
}
