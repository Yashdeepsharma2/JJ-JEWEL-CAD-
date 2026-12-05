using System.Globalization;
using JJ.JewelCad.Contracts;
using JJ.JewelCad.Domain.Materials;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// The material workspace, wired into the main view model.
///
/// <para>Follows the same shape as validation and measurement: the workspace is built lazily so that opening the app never
/// depends on a host, and the transport is injected so that a test can exercise the approval gate without Rhino. When no
/// transport is connected the workspace still opens, still browses the library, still builds proposals — and says plainly that it
/// cannot apply one. That is the difference between an editor that is unusable offline and one that lies about being able to
/// apply a material it never sends.</para>
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private MaterialWorkspaceViewModel? _materialWorkspace;
    private Func<RhinoMaterialRequest, CancellationToken, Task<RhinoMaterialResult?>>? _materialTransport;
    private string _materialStatus = "Choose a material to see what it does and does not claim.";

    /// <summary>The Material Editor workspace, created on first use.</summary>
    public MaterialWorkspaceViewModel MaterialWorkspace => _materialWorkspace ??= new MaterialWorkspaceViewModel(
        MaterialAppearanceCatalogue.CreateDefault(), RunMaterialAsync);

    /// <summary>Whether a material change can reach a host in this build.</summary>
    public bool IsMaterialEditingAvailable => _materialTransport is not null;

    /// <summary>
    /// What the editor last did, in the user's terms.
    ///
    /// Deliberately separate from the workspace's own status: this one is the shell's, and it survives navigating away from the
    /// editor. A user who applied a material and then switched tabs should still be able to see that it happened.
    /// </summary>
    public string MaterialStatus
    {
        get => _materialStatus;
        private set => SetProperty(ref _materialStatus, value);
    }

    /// <summary>
    /// Supplies the transport that sends a material request to Rhino and returns its result.
    ///
    /// Null disables application — but not editing. The library is local; only the document is remote.
    /// </summary>
    public void AttachMaterialTransport(
        Func<RhinoMaterialRequest, CancellationToken, Task<RhinoMaterialResult?>>? runner)
    {
        _materialTransport = runner;
        RaisePropertyChanged(nameof(IsMaterialEditingAvailable));
        if (runner is null)
            MaterialStatus = "Material application is unavailable in this build: no Rhino transport is connected. " +
                             "You can still browse the library and prepare a proposal.";
    }

    /// <summary>
    /// Records the objects the user has selected in Rhino as the targets of the next assignment.
    ///
    /// Replaced wholesale rather than appended: a stale target list would apply a material to something the user selected five
    /// minutes ago and has since deselect.
    /// </summary>
    public void SetMaterialTargets(IEnumerable<string>? objectIds)
    {
        var workspace = MaterialWorkspace;
        workspace.TargetObjectIds.Clear();

        if (objectIds is not null)
            foreach (var id in objectIds.Where(id => !string.IsNullOrWhiteSpace(id)))
                workspace.TargetObjectIds.Add(id);

        MaterialStatus = workspace.TargetObjectIds.Count == 0
            ? "No objects are selected in Rhino, so a material cannot be assigned yet."
            : string.Format(CultureInfo.InvariantCulture, "{0} object(s) selected.", workspace.TargetObjectIds.Count);
    }

    /// <summary>
    /// Interprets a design description and returns the assistant's recommendations, without applying anything.
    ///
    /// The caller shows the result and, if the user picks one, calls <see cref="OfferMaterialRecommendation"/>. Two steps rather
    /// than one so that the assistant's output is always seen by a person before it reaches geometry.
    /// </summary>
    public MaterialCombinationSet RecommendMaterials(string? description) =>
        MaterialAssistant.Interpret(description, MaterialWorkspace.Catalogue);

    /// <summary>
    /// Puts one recommendation in front of the user as a pending proposal.
    ///
    /// Still not an application: the workspace shows it and waits for approval.
    /// </summary>
    public void OfferMaterialRecommendation(MaterialCombination combination, int componentIndex = 0)
    {
        if (combination is null) throw new ArgumentNullException(nameof(combination));
        if (componentIndex < 0 || componentIndex >= combination.Components.Count)
            throw new ArgumentOutOfRangeException(nameof(componentIndex));

        var component = combination.Components[componentIndex];
        var appearance = MaterialWorkspace.Catalogue.LatestVersionOf(component.AppearanceId);
        if (appearance is null)
        {
            MaterialStatus = "That recommendation names a material this build does not have, so it was not offered.";
            return;
        }

        var targets = MaterialWorkspace.TargetObjectIds.ToArray();
        if (targets.Length == 0)
        {
            MaterialStatus = "The assistant recommended a material, but nothing is selected to apply it to.";
            return;
        }

        MaterialWorkspace.ProposeAiRecommendation(appearance, targets, component.Reason.Description);
        MaterialStatus = MaterialWorkspace.ApprovalPrompt;
    }

    /// <summary>
    /// The transport shim. Returns null when unavailable, which the workspace reports as unconfirmed rather than as success.
    /// </summary>
    private Task<RhinoMaterialResult?> RunMaterialAsync(RhinoMaterialRequest request, CancellationToken cancellationToken)
    {
        if (_materialTransport is null)
        {
            MaterialStatus = "No Rhino transport is connected, so the material was not sent. Nothing was changed.";
            return Task.FromResult<RhinoMaterialResult?>(null);
        }

        return _materialTransport(request, cancellationToken);
    }
}
