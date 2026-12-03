using System.Collections.ObjectModel;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Materials;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>How the material list is filtered by category.</summary>
public enum MaterialCategoryFilter
{
    All = 0,
    Metal = 1,
    Gemstone = 2,
    Enamel = 3
}

/// <summary>
/// One appearance as a list row: what it looks like, what it claims, and whether it can be deleted.
///
/// The <see cref="ProvenanceStatement"/> is part of every row rather than a separate detail panel, because the distinction it
/// draws — this looks like gold, it is not necessarily gold — is the thing a user most needs to see at the moment they are
/// choosing.
/// </summary>
public sealed class MaterialPresetViewModel
{
    public MaterialPresetViewModel(MaterialAppearance appearance)
    {
        Appearance = appearance ?? throw new ArgumentNullException(nameof(appearance));

        var diffuse = Appearance.Shader.Diffuse;
        var brush = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(diffuse.Red, diffuse.Green, diffuse.Blue));
        brush.Freeze();
        ColourBrush = brush;
    }

    public MaterialAppearance Appearance { get; }

    public string Id => Appearance.Id;
    public string Name => Appearance.Name;
    public string Category => Appearance.Category.ToString();
    public string Finish => Appearance.Finish.ToString();
    public string ColourHex => Appearance.Shader.Diffuse.ToHex();

    /// <summary>
    /// The swatch fill, built from the appearance's own diffuse colour.
    ///
    /// A frozen <see cref="System.Windows.Media.Brush"/> rather than a hex string: a binding to a string would either fail to
    /// convert or, worse, convert to something that is not the colour the renderer uses.
    /// </summary>
    public System.Windows.Media.Brush ColourBrush { get; }

    /// <summary>True when dark text reads well on this colour, so a swatch label is never lost against its background.</summary>
    public bool NeedsDarkText => Appearance.Shader.Diffuse.NeedsDarkText;

    /// <summary>What this appearance does and does not claim.</summary>
    public string Disclaimer => Appearance.ProvenanceStatement;

    /// <summary>Built-in presets cannot be deleted, only copied.</summary>
    public bool CanDelete => !Appearance.IsBuiltIn;

    /// <summary>Whether a physical material is linked, shown as a badge so the user can see the composition claim at a glance.</summary>
    public bool HasPhysicalLink => Appearance.HasPhysicalLink;

    /// <summary>The linked material, or a sentence saying none is linked.</summary>
    public string PhysicalMaterial => Appearance.HasPhysicalLink
        ? $"{Appearance.PhysicalMaterialId} v{Appearance.PhysicalMaterialVersion}"
        : "No physical material linked — this appearance makes no composition claim";

    public override string ToString() => $"{Name} [{Category}]";
}

/// <summary>
/// The Material Editor workspace.
///
/// <para><b>What this view model owns.</b> Browsing, filtering and searching the appearance library; building an assignment;
/// and the <b>approval gate</b> in front of applying one. It owns no shader arithmetic: every colour and every number is read
/// from a <see cref="MaterialAppearance"/> that came from the domain, so the editor cannot display a parameter the renderer
/// never received.</para>
///
/// <para><b>The approval gate.</b> Nothing is applied to the Rhino document until
/// <see cref="ApprovePendingCommand"/> is executed on a proposal the user has actually looked at. This exists because Task 9.5
/// requires explicit approval before an AI-proposed assignment, and the same gate serves a user's own edit — one rule, not two
/// — so there is no path by which a material reaches geometry without a deliberate act.</para>
/// </summary>
public sealed class MaterialWorkspaceViewModel : ObservableObject
{
    private readonly Func<RhinoMaterialRequest, CancellationToken, Task<RhinoMaterialResult?>>? _apply;

    private MaterialAppearanceCatalogue _catalogue;
    private MaterialPresetViewModel? _selected;
    private MaterialCategoryFilter _filter = MaterialCategoryFilter.All;
    private string _searchText = string.Empty;
    private bool _isApplying;
    private string? _statusMessage;
    private bool _pendingApprovalIsAiProposed;
    private string? _pendingProposalExplanation;

    public MaterialWorkspaceViewModel(
        MaterialAppearanceCatalogue? catalogue = null,
        Func<RhinoMaterialRequest, CancellationToken, Task<RhinoMaterialResult?>>? apply = null)
    {
        _catalogue = catalogue ?? MaterialAppearanceCatalogue.CreateDefault();
        _apply = apply;

        RefreshCommand = new RelayCommand(() => Refresh());
        SelectCommand = new RelayCommand(Select, () => Selected is not null);
        DuplicateCommand = new RelayCommand(Duplicate, () => Selected is not null);
        // Enabled whenever a material is chosen, even with no targets yet. A disabled button explains nothing; pressing it with
        // no selection in Rhino should say what to do, which is what PrepareAssignment does.
        AssignCommand = new RelayCommand(PrepareAssignment, () => Selected is not null);
        ApprovePendingCommand = new AsyncRelayCommand(ApprovePendingAsync, () => CanApprovePending);
        DiscardPendingCommand = new RelayCommand(DiscardPending, () => HasPendingProposal);

        Refresh();
    }

    /// <summary>
    /// The catalogue this editor is displaying.
    ///
    /// Exposed so that a caller resolving an id — the assistant's recommendation, a saved design being reopened — resolves it
    /// against the same set of appearances the editor is showing. Resolving against a second, separately built catalogue would
    /// work today and silently diverge the moment the user added a preset.
    /// </summary>
    public MaterialAppearanceCatalogue Catalogue => _catalogue;

    /// <summary>The appearance rows currently shown, after filtering and search.</summary>
    public ObservableCollection<MaterialPresetViewModel> Presets { get; } = new();

    /// <summary>Objects the next assignment will be applied to.</summary>
    public ObservableCollection<string> TargetObjectIds { get; } = new();

    public RelayCommand RefreshCommand { get; }
    public RelayCommand SelectCommand { get; }
    public RelayCommand DuplicateCommand { get; }
    public RelayCommand AssignCommand { get; }
    public AsyncRelayCommand ApprovePendingCommand { get; }
    public RelayCommand DiscardPendingCommand { get; }

    /// <summary>The selected appearance, or null.</summary>
    public MaterialPresetViewModel? Selected
    {
        get => _selected;
        private set
        {
            if (!SetProperty(ref _selected, value)) return;
            RaisePropertyChanged(nameof(SelectedDisclaimer));
            RaisePropertyChanged(nameof(SelectedPhysicalMaterial));
            RaisePropertyChanged(nameof(HasSelection));
            RaiseCommands();
        }
    }

    public bool HasSelection => Selected is not null;

    /// <summary>The disclaimer for the selected appearance, shown wherever a material is chosen.</summary>
    public string SelectedDisclaimer => Selected?.Disclaimer
        ?? "Select a material to see what it does and does not claim.";

    public string SelectedPhysicalMaterial => Selected?.PhysicalMaterial ?? string.Empty;

    /// <summary>
    /// The assignment awaiting approval, or null.
    ///
    /// A proposal is a material and its targets, held here until the user approves it. It is built but not sent: the document
    /// has not been touched and cannot have been.
    /// </summary>
    public RhinoMaterialApplication? PendingApplication { get; private set; }

    public bool HasPendingProposal => PendingApplication is not null;

    /// <summary>Whether the pending proposal came from the AI assistant rather than the user's own selection.</summary>
    public bool PendingApprovalIsAiProposed
    {
        get => _pendingApprovalIsAiProposed;
        private set
        {
            if (SetProperty(ref _pendingApprovalIsAiProposed, value)) RaisePropertyChanged(nameof(ApprovalPrompt));
        }
    }

    /// <summary>What the pending proposal will do, in the user's terms, so approval is informed rather than a rubber stamp.</summary>
    public string? PendingProposalExplanation
    {
        get => _pendingProposalExplanation;
        private set
        {
            if (SetProperty(ref _pendingProposalExplanation, value)) RaisePropertyChanged(nameof(ApprovalPrompt));
        }
    }

    /// <summary>The sentence shown next to the Approve button.</summary>
    public string ApprovalPrompt => PendingApplication is null
        ? "Nothing is waiting for approval."
        : (PendingApprovalIsAiProposed ? "The assistant proposes: " : "About to apply: ") +
          $"{PendingProposalExplanation} to {PendingApplication.TargetObjectIds.Count} object(s). " +
          "Nothing is changed until you approve.";

    /// <summary>
    /// Whether the pending proposal can be approved.
    ///
    /// Requires a proposal, targets, and an available transport. It deliberately does not require anything about the material
    /// itself: if the domain built the appearance, it is well-formed.
    /// </summary>
    public bool CanApprovePending =>
        PendingApplication is not null && PendingApplication.TargetObjectIds.Count > 0 && _apply is not null && !_isApplying;

    /// <summary>The category filter.</summary>
    public MaterialCategoryFilter Filter
    {
        get => _filter;
        set
        {
            if (!SetProperty(ref _filter, value)) return;
            Refresh();
        }
    }

    /// <summary>The search text. Matches name, id, description and finish.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!SetProperty(ref _searchText, value ?? string.Empty)) return;
            Refresh();
        }
    }

    public bool IsApplying
    {
        get => _isApplying;
        private set
        {
            if (!SetProperty(ref _isApplying, value)) return;
            RaiseCommands();
        }
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    /// <summary>
    /// Rebuilds the visible rows from the catalogue, applying the category filter and the search.
    ///
    /// Both are applied in that order because a user who has filtered to metals and then searches "gold" expects gold metals,
    /// not every gold thing in the library.
    /// </summary>
    public void Refresh()
    {
        var matches = _filter switch
        {
            MaterialCategoryFilter.Metal => _catalogue.InCategory(MaterialCategory.Metal),
            MaterialCategoryFilter.Gemstone => _catalogue.InCategory(MaterialCategory.Gemstone),
            MaterialCategoryFilter.Enamel => _catalogue.InCategory(MaterialCategory.Enamel),
            _ => _catalogue.Latest
        };

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var needle = SearchText.Trim();
            matches = matches.Where(appearance =>
                appearance.Name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0 ||
                appearance.Id.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (appearance.Description?.IndexOf(needle, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                appearance.Finish.ToString().IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        }

        Presets.Clear();
        foreach (var appearance in matches)
            Presets.Add(new MaterialPresetViewModel(appearance));

        // Keep the selection if it survived the filter; otherwise clear it rather than leaving a stale row highlighted.
        var stillVisible = Selected is null ? null : Presets.FirstOrDefault(row => row.Id == Selected.Id);
        if (stillVisible is null) Selected = null;

        StatusMessage = Presets.Count == 0
            ? "No material matches this filter and search."
            : null;
    }

    /// <summary>Selects an appearance by id, for a caller responding to the user clicking a swatch.</summary>
    public void SelectById(string appearanceId)
    {
        var match = Presets.FirstOrDefault(row => string.Equals(row.Id, appearanceId, StringComparison.OrdinalIgnoreCase));
        if (match is not null) Selected = match;
    }

    private void Select()
    {
        // Selection is set by the view binding; this command exists so keyboard activation behaves the same as a click.
        if (Selected is not null) StatusMessage = $"{Selected.Name} selected.";
    }

    /// <summary>
    /// Duplicates the selected built-in as a user-owned appearance.
    ///
    /// The copy gets a new id derived from the source, so it can be edited without changing what every existing design sees.
    /// </summary>
    private void Duplicate()
    {
        if (Selected is null) return;

        var source = Selected.Appearance;
        var newId = source.Id + ".user." + Guid.NewGuid().ToString("N").Substring(0, 8);

        try
        {
            // A built-in is duplicated into a user preset; a user preset is copied directly. Going through the built-in path for
            // a user copy would be refused by the catalogue, which is exactly what it is there to prevent.
            var copy = source.IsBuiltIn
                ? MaterialAppearanceCatalogue.DuplicateAsUserPreset(source, newId, source.Name + " (copy)")
                : source.DuplicatedAs(newId, source.Name + " (copy)");
            _catalogue = new MaterialAppearanceCatalogue(_catalogue.EveryVersion().Append(copy));
            Refresh();
            SelectById(copy.Id);
            StatusMessage = $"Created '{copy.Name}'. It is yours to edit.";
        }
        catch (Exception exception) when (exception is DomainValidationException or ArgumentException)
        {
            StatusMessage = "The material could not be duplicated: " + exception.Message;
        }
    }

    /// <summary>
    /// Builds a proposal from the selection and the targets, leaving it pending approval.
    ///
    /// This does not contact the host. That is the point: the method that changes the document is a different method, reachable
    /// only through <see cref="ApprovePendingCommand"/>.
    /// </summary>
    private void PrepareAssignment()
    {
        if (Selected is null) return;
        if (TargetObjectIds.Count == 0)
        {
            StatusMessage = "Select at least one object in Rhino before assigning a material.";
            return;
        }

        Propose(Selected.Appearance, TargetObjectIds, isAiProposed: false,
            explanation: $"'{Selected.Name}' ({Selected.Category}, {Selected.Finish})");
    }

    /// <summary>
    /// Offers an AI-recommended appearance as a pending proposal.
    ///
    /// Called by the assistant when it recommends a material. It cannot apply anything itself; the same approval gate stands in
    /// front of it, and <see cref="PendingApprovalIsAiProposed"/> makes clear whose idea it was.
    /// </summary>
    public void ProposeAiRecommendation(MaterialAppearance appearance, IEnumerable<string> targetObjectIds, string rationale)
    {
        if (appearance is null) throw new ArgumentNullException(nameof(appearance));
        if (targetObjectIds is null) throw new ArgumentNullException(nameof(targetObjectIds));

        var targets = targetObjectIds.Where(id => !string.IsNullOrWhiteSpace(id)).ToArray();
        if (targets.Length == 0)
        {
            StatusMessage = "The assistant suggested a material, but no objects were selected to apply it to.";
            return;
        }

        Propose(appearance, targets, isAiProposed: true,
            explanation: $"'{appearance.Name}' — {rationale}");
    }

    private void Propose(MaterialAppearance appearance, IEnumerable<string> targets, bool isAiProposed, string explanation)
    {
        try
        {
            PendingApplication = ToApplication(appearance, targets);
            PendingApprovalIsAiProposed = isAiProposed;
            PendingProposalExplanation = explanation;
            StatusMessage = null;
            RaisePropertyChanged(nameof(PendingApplication));
            RaisePropertyChanged(nameof(HasPendingProposal));
            RaisePropertyChanged(nameof(ApprovalPrompt));
            RaiseCommands();
        }
        catch (ArgumentException exception)
        {
            StatusMessage = "The material could not be prepared: " + exception.Message;
        }
    }

    private void DiscardPending()
    {
        PendingApplication = null;
        PendingProposalExplanation = null;
        PendingApprovalIsAiProposed = false;
        StatusMessage = "The proposal was discarded. Nothing was changed.";
        RaisePropertyChanged(nameof(PendingApplication));
        RaisePropertyChanged(nameof(HasPendingProposal));
        RaisePropertyChanged(nameof(ApprovalPrompt));
        RaiseCommands();
    }

    /// <summary>
    /// The only method that changes the Rhino document.
    ///
    /// It sends the pending proposal and reports what came back. A refusal from the host is shown, not swallowed, and the
    /// proposal stays on screen so the user can see what was refused against what they approved.
    /// </summary>
    private async Task ApprovePendingAsync(CancellationToken cancellationToken)
    {
        if (PendingApplication is not { } application || _apply is null) return;

        IsApplying = true;
        StatusMessage = "Applying the material…";
        try
        {
            var result = await _apply(
                new RhinoMaterialRequest(RhinoMaterialOperationKind.Apply, documentId: null, application), cancellationToken)
                .ConfigureAwait(true);

            if (result is null)
            {
                // A null result is not a success. Saying so is what stops the UI reporting a change that never happened.
                StatusMessage = "The host returned no material result, so the material was not confirmed as applied.";
                return;
            }

            if (result.Refusals.Count > 0)
            {
                StatusMessage = $"Applied to {result.AppliedCount} of {application.TargetObjectIds.Count} objects. " +
                                string.Join(" ", result.Refusals);
                return;
            }

            if (result.Warnings.Count > 0)
            {
                StatusMessage = $"Applied to {result.AppliedCount} object(s). " + string.Join(" ", result.Warnings);
            }
            else
            {
                StatusMessage = $"Applied '{Selected?.Name ?? application.AppearanceId}' to {result.AppliedCount} object(s).";
            }

            // Only a confirmed change clears the proposal.
            PendingApplication = null;
            PendingProposalExplanation = null;
            PendingApprovalIsAiProposed = false;
            RaisePropertyChanged(nameof(PendingApplication));
            RaisePropertyChanged(nameof(HasPendingProposal));
            RaisePropertyChanged(nameof(ApprovalPrompt));
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "The material change was cancelled. Re-read the document before assuming it was applied.";
        }
        catch (Exception exception)
        {
            StatusMessage = "The material change could not be completed: " + exception.Message;
        }
        finally
        {
            IsApplying = false;
            RaiseCommands();
        }
    }

    /// <summary>
    /// Converts a domain appearance into the wire payload.
    ///
    /// This is the one place the desktop's appearance becomes something the plugin will use, so the conversion is explicit and
    /// total: every shader parameter the plugin needs is copied, and nothing is derived that the domain did not state.
    /// </summary>
    public static RhinoMaterialApplication ToApplication(MaterialAppearance appearance, IEnumerable<string> targets)
    {
        if (appearance is null) throw new ArgumentNullException(nameof(appearance));

        var shader = appearance.Shader;
        return new RhinoMaterialApplication(
            appearance.Id,
            appearance.Version,
            appearance.Category.ToString(),
            shader.Diffuse.Red,
            shader.Diffuse.Green,
            shader.Diffuse.Blue,
            shader.Reflectivity,
            shader.Roughness,
            shader.Transparency,
            shader.IndexOfRefraction,
            shader.Metallic,
            shader.FresnelReflections,
            appearance.PhysicalMaterialId,
            appearance.PhysicalMaterialVersion,
            appearance.Finish.ToString(),
            diffuseTexturePath: appearance.Texture?.Slot == TextureSlot.Diffuse ? appearance.Texture.Path : null,
            bumpTexturePath: appearance.Texture?.Slot == TextureSlot.Bump ? appearance.Texture.Path : null,
            targetObjectIds: targets.ToArray());
    }

    private void RaiseCommands()
    {
        SelectCommand.RaiseCanExecuteChanged();
        DuplicateCommand.RaiseCanExecuteChanged();
        AssignCommand.RaiseCanExecuteChanged();
        ApprovePendingCommand.RaiseCanExecuteChanged();
        DiscardPendingCommand.RaiseCanExecuteChanged();
    }
}
