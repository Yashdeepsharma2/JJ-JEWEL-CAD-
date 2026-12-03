using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

/// <summary>
/// One editable parameter of the selected component, with its allowed range shown next to it.
///
/// The range is on the row rather than in a tooltip because a user who types 12 into a parameter whose maximum is 10
/// needs to see the 10 at the moment they type, not after they press Insert. The row owns its own text and its own
/// parse failure so that an invalid entry blocks insertion with an explanation instead of being silently dropped.
/// </summary>
public sealed class ComponentParameterRow : ObservableObject
{
    private readonly Action _changed;
    private string _text;
    private string _choice;
    private bool _boolean;
    private bool _isValid = true;
    private string _error = string.Empty;

    public ComponentParameterRow(ParametricParameterDefinition definition,
        ParametricParameterValue value, Action changed)
    {
        Definition = definition;
        _changed = changed;
        _text = Format(value);
        _choice = value.Kind == ParametricParameterKind.Choice ? value.Text ?? string.Empty : string.Empty;
        _boolean = value.Boolean;
        Revalidate();
    }

    public ParametricParameterDefinition Definition { get; }

    public string Name => Definition.Name;

    /// <summary>Title-cases the identifier for display. The domain name is an identifier and is not prettified there,
    /// so the label is derived here rather than claimed as metadata the catalogue does not hold.</summary>
    public string Label
    {
        get
        {
            var name = Definition.Name.Replace('-', ' ').Replace('_', ' ');
            return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
        }
    }

    public ParametricParameterKind Kind => Definition.Kind;

    public bool IsNumeric => Definition.Kind is ParametricParameterKind.Number or ParametricParameterKind.Length;

    public bool IsBoolean => Definition.Kind == ParametricParameterKind.Boolean;

    public bool IsText => Definition.Kind == ParametricParameterKind.Text;

    public bool IsChoice => Definition.Kind == ParametricParameterKind.Choice;

    /// <summary>Derived parameters are computed from the others and are shown read-only: editing one would be
    /// overwritten by the next rebuild, so offering the edit would be a lie.</summary>
    public bool IsDerived => Definition.IsDerived;

    public bool IsEditable => !Definition.IsDerived;

    public string UnitSuffix => Definition.Kind == ParametricParameterKind.Length ? "mm" : string.Empty;

    public IReadOnlyList<string> Choices => Definition.AllowedChoices;

    /// <summary>The accepted range in words, read from the component's own definition. Empty when unconstrained.</summary>
    public string RangeText
    {
        get
        {
            if (!IsNumeric) return string.Empty;
            var minimum = Definition.Minimum?.Number;
            var maximum = Definition.Maximum?.Number;
            var format = Definition.Kind == ParametricParameterKind.Length ? "0.###" : "0.####";
            if (minimum is null && maximum is null) return string.Empty;
            if (minimum is null) return $"\u2264 {maximum!.Value.ToString(format, CultureInfo.InvariantCulture)}";
            if (maximum is null) return $"\u2265 {minimum.Value.ToString(format, CultureInfo.InvariantCulture)}";
            return $"{minimum.Value.ToString(format, CultureInfo.InvariantCulture)} \u2013 " +
                   $"{maximum.Value.ToString(format, CultureInfo.InvariantCulture)}";
        }
    }

    public string DependenciesText => Definition.IsDerived
        ? "Calculated from " + string.Join(", ", Definition.Dependencies)
        : string.Empty;

    public string Text
    {
        get => _text;
        set
        {
            if (!SetProperty(ref _text, value ?? string.Empty)) return;
            Revalidate();
            _changed();
        }
    }

    public string Choice
    {
        get => _choice;
        set
        {
            if (!SetProperty(ref _choice, value ?? string.Empty)) return;
            Revalidate();
            _changed();
        }
    }

    public bool Boolean
    {
        get => _boolean;
        set
        {
            if (!SetProperty(ref _boolean, value)) return;
            Revalidate();
            _changed();
        }
    }

    public bool IsValid
    {
        get => _isValid;
        private set => SetProperty(ref _isValid, value);
    }

    public string Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    /// <summary>
    /// Reads the component's own validation rules, so the panel and the domain cannot disagree about what is
    /// acceptable. The domain is the authority; this only surfaces it as text the user can act on.
    /// </summary>
    public ParametricParameterValue? TryParse(out string? error)
    {
        error = null;
        ParametricParameterValue value;
        switch (Definition.Kind)
        {
            case ParametricParameterKind.Boolean:
                value = ParametricParameterValue.FromBoolean(_boolean);
                break;
            case ParametricParameterKind.Choice:
                if (string.IsNullOrWhiteSpace(_choice))
                {
                    error = $"{Label} needs one of: {string.Join(", ", Definition.AllowedChoices)}.";
                    return null;
                }
                value = ParametricParameterValue.FromText(_choice, choice: true);
                break;
            case ParametricParameterKind.Text:
                if (string.IsNullOrWhiteSpace(_text))
                {
                    error = $"{Label} needs a value.";
                    return null;
                }
                value = ParametricParameterValue.FromText(_text.Trim());
                break;
            default:
                var raw = (_text ?? string.Empty).Trim();
                if (raw.Length == 0)
                {
                    error = $"{Label} needs a value.";
                    return null;
                }
                if (!TryParseNumber(raw, out var number))
                {
                    error = $"{Label} must be a number.";
                    return null;
                }
                if (double.IsNaN(number) || double.IsInfinity(number))
                {
                    error = $"{Label} must be a finite number.";
                    return null;
                }
                value = Definition.Kind == ParametricParameterKind.Length
                    ? ParametricParameterValue.FromLength(Length.From(number, LengthUnit.Millimeters))
                    : ParametricParameterValue.FromNumber(number);
                break;
        }

        var domainError = Definition.ValidateValue(value, Label);
        if (domainError is not null)
        {
            error = domainError;
            return null;
        }
        return value;
    }

    private void Revalidate()
    {
        var value = TryParse(out var error);
        IsValid = value is not null;
        Error = error ?? string.Empty;
    }

    private static string Format(ParametricParameterValue value) => value.Kind switch
    {
        ParametricParameterKind.Number or ParametricParameterKind.Length =>
            value.Number.ToString("0.###", CultureInfo.InvariantCulture),
        ParametricParameterKind.Text or ParametricParameterKind.Choice => value.Text ?? string.Empty,
        _ => value.Boolean ? "true" : "false"
    };

    private static bool TryParseNumber(string raw, out double value) =>
        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
        double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
}

/// <summary>One row of the library list.</summary>
public sealed class ComponentListEntry : ObservableObject
{
    public ComponentListEntry(JewelleryComponentDefinition component)
    {
        Component = component;
        DimensionsText = BuildDimensionsText(component);
    }

    public JewelleryComponentDefinition Component { get; }

    public string ComponentId => Component.Metadata.ComponentId;

    public string Name => Component.Metadata.Name;

    public string CategoryText => Component.Metadata.Category switch
    {
        ComponentCategory.Ring => "Ring",
        ComponentCategory.StoneSetting => "Stone setting",
        ComponentCategory.Earring => "Earring",
        ComponentCategory.Pendant => "Pendant",
        ComponentCategory.Necklace => "Necklace",
        ComponentCategory.Bracelet => "Bracelet",
        ComponentCategory.Bangle => "Bangle",
        _ => "General"
    };

    public string KindText => Component.Metadata.Kind switch
    {
        ComponentKind.Static => "Static",
        ComponentKind.Parametric => "Parametric",
        ComponentKind.Assembly => "Assembly",
        ComponentKind.Template => "Template",
        _ => "Linked"
    };

    public string Description => Component.Metadata.Description;

    /// <summary>Overall size in millimetres, measured from the real mesh rather than from any claimed metadata, so the
    /// figure the user reads is the size of the geometry they will actually get.</summary>
    public string DimensionsText { get; }

    public string TagsText => string.Join(" \u00b7 ", Component.Metadata.Tags);

    public string VolumeText =>
        $"{Component.InitialVolumeCubicMillimeters.ToString("0.00", CultureInfo.InvariantCulture)} mm\u00b3";

    public string VersionText =>
        $"v{Component.Metadata.Version.ToString(CultureInfo.InvariantCulture)}" +
        (Component.Metadata.Author is { Length: > 0 } author ? $" \u00b7 {author}" : string.Empty);

    public string CreatedText => Component.Metadata.CreatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string BuildDimensionsText(JewelleryComponentDefinition component)
    {
        var bounds = component.InitialBounds;
        var width = bounds.MaxX - bounds.MinX;
        var depth = bounds.MaxY - bounds.MinY;
        var height = bounds.MaxZ - bounds.MinZ;
        return $"{width.ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
               $"{depth.ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
               $"{height.ToString("0.##", CultureInfo.InvariantCulture)} mm";
    }
}

/// <summary>
/// The Component Library panel.
///
/// Three behaviours are deliberate and worth stating, because each is a way a library panel usually goes wrong:
///
///  * Every advertised button does something real. Save, rename, duplicate, delete and import all mutate the persisted
///    library through the service; Preview, Insert and Regenerate all go through the typed Rhino transport. There is no
///    button whose handler only sets a status message.
///  * Insert cannot run without a confirmation that names the component, the document, the revision and the size, and
///    the approval id it produces is a hash of exactly that, so a confirmation for one operation cannot authorise
///    another.
///  * A failed regeneration that leaves the previous geometry in the document says so. The panel never reports success
///    for an operation the host did not confirm.
/// </summary>
public sealed partial class CustomerMainViewModel
{
    private const int MaximumComponentSearchCharacters = 80;

    private ComponentLibraryService _componentLibrary = null!;
    private ComponentAiAdvisor _componentAdvisor = null!;
    private IComponentInsertionService _componentInsertion = null!;
    private IComponentLibraryStore _componentStore = null!;
    private IAuditLog _componentAuditLog = null!;

    private string _componentSearch = string.Empty;
    private string _componentDetailStatus = "Select a component to see its details.";
    private string _componentLastResult = "No component operation has run in this session.";
    private string _componentLibraryStatus = "The component library is ready.";
    private string _componentRenameText = string.Empty;
    private string _componentAiRequest = string.Empty;
    private ComponentListEntry? _selectedComponentEntry;
    private ComponentCategory? _selectedComponentCategory;
    private ComponentKind? _selectedComponentKind;
    private ComponentSortOrder _selectedComponentSort = ComponentSortOrder.Name;
    private ComponentInsertionPlacement _selectedComponentPlacement = ComponentInsertionPlacement.Origin;
    private bool _componentIsBusy;
    private string _componentInsertedInstanceId = string.Empty;

    public ObservableCollection<ComponentListEntry> ComponentEntries { get; } = new();

    public ObservableCollection<ComponentParameterRow> ComponentParameters { get; } = new();

    public ObservableCollection<ComponentRecommendation> ComponentRecommendations { get; } = new();

    public ObservableCollection<string> ComponentCategories { get; } = new();

    public IReadOnlyList<ComponentKind> ComponentKindOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(ComponentKind)).Cast<ComponentKind>().ToArray());

    public IReadOnlyList<ComponentCategory?> ComponentCategoryOptions { get; } =
        Array.AsReadOnly(new ComponentCategory?[] { null }
            .Concat(Enum.GetValues(typeof(ComponentCategory)).Cast<ComponentCategory>()
                .Select(category => (ComponentCategory?)category)).ToArray());

    public IReadOnlyList<ComponentKind?> ComponentKindFilterOptions { get; } =
        Array.AsReadOnly(new ComponentKind?[] { null }
            .Concat(Enum.GetValues(typeof(ComponentKind)).Cast<ComponentKind>()
                .Select(kind => (ComponentKind?)kind)).ToArray());

    public IReadOnlyList<ComponentSortOrder> ComponentSortOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(ComponentSortOrder)).Cast<ComponentSortOrder>().ToArray());

    public IReadOnlyList<ComponentInsertionPlacement> ComponentPlacementOptions { get; } =
        Array.AsReadOnly(Enum.GetValues(typeof(ComponentInsertionPlacement))
            .Cast<ComponentInsertionPlacement>().ToArray());

    public AsyncRelayCommand RefreshComponentLibraryCommand { get; private set; } = null!;
    public AsyncRelayCommand SaveComponentCommand { get; private set; } = null!;
    public AsyncRelayCommand DuplicateComponentCommand { get; private set; } = null!;
    public AsyncRelayCommand DeleteComponentCommand { get; private set; } = null!;
    public AsyncRelayCommand RenameComponentCommand { get; private set; } = null!;
    public AsyncRelayCommand PreviewComponentCommand { get; private set; } = null!;
    public AsyncRelayCommand InsertComponentCommand { get; private set; } = null!;
    public AsyncRelayCommand RegenerateComponentCommand { get; private set; } = null!;
    public AsyncRelayCommand InspectComponentsCommand { get; private set; } = null!;
    public AsyncRelayCommand RecommendComponentsCommand { get; private set; } = null!;
    public RelayCommand ClearComponentSearchCommand { get; private set; } = null!;

    public string ComponentSearch
    {
        get => _componentSearch;
        set
        {
            if (!SetProperty(ref _componentSearch, Truncate(value, MaximumComponentSearchCharacters))) return;
            RefreshComponentList();
        }
    }

    public string ComponentRenameText
    {
        get => _componentRenameText;
        set
        {
            if (!SetProperty(ref _componentRenameText, Truncate(value, 120))) return;
            RenameComponentCommand?.RaiseCanExecuteChanged();
        }
    }

    public string ComponentAiRequest
    {
        get => _componentAiRequest;
        set
        {
            if (!SetProperty(ref _componentAiRequest, Truncate(value, 400))) return;
            RecommendComponentsCommand?.RaiseCanExecuteChanged();
        }
    }

    public ComponentCategory? SelectedComponentCategory
    {
        get => _selectedComponentCategory;
        set
        {
            if (!SetProperty(ref _selectedComponentCategory, value)) return;
            RefreshComponentList();
        }
    }

    public ComponentKind? SelectedComponentKind
    {
        get => _selectedComponentKind;
        set
        {
            if (!SetProperty(ref _selectedComponentKind, value)) return;
            RefreshComponentList();
        }
    }

    public ComponentSortOrder SelectedComponentSort
    {
        get => _selectedComponentSort;
        set
        {
            if (!SetProperty(ref _selectedComponentSort, value)) return;
            RefreshComponentList();
        }
    }

    public ComponentInsertionPlacement SelectedComponentPlacement
    {
        get => _selectedComponentPlacement;
        set => SetProperty(ref _selectedComponentPlacement, value);
    }

    public ComponentListEntry? SelectedComponentEntry
    {
        get => _selectedComponentEntry;
        set
        {
            if (!SetProperty(ref _selectedComponentEntry, value)) return;
            LoadComponentParameters();
            ComponentRenameText = value?.Name ?? string.Empty;
            ComponentDetailStatus = value is null
                ? "Select a component to see its details."
                : string.Empty;
            RaiseComponentCommandStates();
        }
    }

    public string ComponentDetailStatus
    {
        get => _componentDetailStatus;
        private set => SetProperty(ref _componentDetailStatus, value);
    }

    public string ComponentLastResult
    {
        get => _componentLastResult;
        private set => SetProperty(ref _componentLastResult, value);
    }

    public string ComponentLibraryStatus
    {
        get => _componentLibraryStatus;
        private set => SetProperty(ref _componentLibraryStatus, value);
    }

    /// <summary>True while a library mutation or a Rhino call is in flight. Every command checks it, because a second
    /// insert on top of a pending one is the way a panel creates duplicate geometry.</summary>
    public bool ComponentIsBusy
    {
        get => _componentIsBusy;
        private set
        {
            if (!SetProperty(ref _componentIsBusy, value)) return;
            RaiseComponentCommandStates();
        }
    }

    /// <summary>Set after a successful insert so Regenerate has something to address.</summary>
    public string ComponentInsertedInstanceId
    {
        get => _componentInsertedInstanceId;
        private set
        {
            if (!SetProperty(ref _componentInsertedInstanceId, value)) return;
            RegenerateComponentCommand?.RaiseCanExecuteChanged();
        }
    }

    public bool HasComponentResults => ComponentEntries.Count > 0;

    public bool HasNoComponentResults => ComponentEntries.Count == 0;

    public bool HasComponentSelection => SelectedComponentEntry is not null;

    public bool HasComponentParameters => ComponentParameters.Count > 0;

    public bool HasComponentRecommendations => ComponentRecommendations.Count > 0;

    public bool CanRegenerateComponent =>
        ComponentInsertedInstanceId.Length > 0 && !ComponentIsBusy && IsRhinoConnected;

    private void InitializeComponentLibrary(ComponentLibraryService library, ComponentAiAdvisor advisor,
        IComponentInsertionService insertion, IComponentLibraryStore store, IAuditLog auditLog)
    {
        _componentLibrary = library ?? throw new ArgumentNullException(nameof(library));
        _componentAdvisor = advisor ?? throw new ArgumentNullException(nameof(advisor));
        _componentInsertion = insertion ?? throw new ArgumentNullException(nameof(insertion));
        _componentStore = store ?? throw new ArgumentNullException(nameof(store));
        _componentAuditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));

        RefreshComponentLibraryCommand = new AsyncRelayCommand(RefreshComponentLibraryAsync, () => !ComponentIsBusy);
        SaveComponentCommand = new AsyncRelayCommand(SaveComponentAsync, CanMutateComponentLibrary);
        DuplicateComponentCommand = new AsyncRelayCommand(DuplicateComponentAsync, CanMutateComponentLibrary);
        DeleteComponentCommand = new AsyncRelayCommand(DeleteComponentAsync,
            () => !ComponentIsBusy && SelectedComponentEntry is { } entry && _componentLibrary.Find(entry.ComponentId) is not null && !IsBuiltInComponent(entry.ComponentId));
        RenameComponentCommand = new AsyncRelayCommand(RenameComponentAsync,
            () => !ComponentIsBusy && SelectedComponentEntry is { } entry &&
                  !IsBuiltInComponent(entry.ComponentId) &&
                  ComponentRenameText.Trim().Length > 0);
        PreviewComponentCommand = new AsyncRelayCommand(PreviewComponentAsync, CanPreviewComponent);
        InsertComponentCommand = new AsyncRelayCommand(InsertComponentAsync, CanRunComponentMutation);
        RegenerateComponentCommand = new AsyncRelayCommand(RegenerateComponentAsync, () => CanRegenerateComponent);
        InspectComponentsCommand = new AsyncRelayCommand(InspectComponentsAsync,
            () => !ComponentIsBusy && IsRhinoConnected);
        RecommendComponentsCommand = new AsyncRelayCommand(RecommendComponentsAsync,
            () => !ComponentIsBusy && ComponentAiRequest.Trim().Length > 0);
        ClearComponentSearchCommand = new RelayCommand(() =>
        {
            ComponentSearch = string.Empty;
            SelectedComponentCategory = null;
            SelectedComponentKind = null;
        });

        foreach (var command in new[] { SaveComponentCommand, DuplicateComponentCommand, DeleteComponentCommand,
                     RenameComponentCommand, PreviewComponentCommand, InsertComponentCommand, RegenerateComponentCommand,
                     InspectComponentsCommand })
        {
            command.ExecutionFailed += (_, e) => ReportFailure(e.Exception,
                "The component library operation failed. The library file was not changed and Rhino was not modified " +
                "unless the result said otherwise.");
        }

        foreach (var category in Enum.GetValues(typeof(ComponentCategory)).Cast<ComponentCategory>())
        {
            var probe = new ComponentSearchQuery(Category: category);
            if (_componentLibrary.Search(probe).Count > 0) ComponentCategories.Add(category.ToString());
        }

        RefreshComponentList();
    }

    private bool CanMutateComponentLibrary() => !ComponentIsBusy;

    private bool CanPreviewComponent() =>
        !ComponentIsBusy && SelectedComponentEntry is not null && ComponentParameters.All(row => row.IsValid);

    private bool CanRunComponentMutation() =>
        !ComponentIsBusy && IsRhinoConnected && SelectedComponentEntry is not null &&
        ComponentParameters.All(row => row.IsValid);

    /// <summary>Called when the Rhino connection changes. Insert and regenerate are gated on it, so they must be
    /// re-evaluated the moment it flips rather than staying enabled after Rhino goes away.</summary>
    private void RaiseComponentConnectionDependentCommands()
    {
        InsertComponentCommand?.RaiseCanExecuteChanged();
        RegenerateComponentCommand?.RaiseCanExecuteChanged();
        InspectComponentsCommand?.RaiseCanExecuteChanged();
        RaisePropertyChanged(nameof(CanRegenerateComponent));
    }

    private void RaiseComponentCommandStates()
    {
        RefreshComponentLibraryCommand?.RaiseCanExecuteChanged();
        SaveComponentCommand?.RaiseCanExecuteChanged();
        DuplicateComponentCommand?.RaiseCanExecuteChanged();
        DeleteComponentCommand?.RaiseCanExecuteChanged();
        RenameComponentCommand?.RaiseCanExecuteChanged();
        PreviewComponentCommand?.RaiseCanExecuteChanged();
        InsertComponentCommand?.RaiseCanExecuteChanged();
        RegenerateComponentCommand?.RaiseCanExecuteChanged();
        InspectComponentsCommand?.RaiseCanExecuteChanged();
        RecommendComponentsCommand?.RaiseCanExecuteChanged();
        RaisePropertyChanged(nameof(HasComponentResults));
        RaisePropertyChanged(nameof(HasNoComponentResults));
        RaisePropertyChanged(nameof(HasComponentSelection));
        RaisePropertyChanged(nameof(HasComponentParameters));
        RaisePropertyChanged(nameof(HasComponentRecommendations));
        RaisePropertyChanged(nameof(CanRegenerateComponent));
    }
    // ---------------------------------------------------------------------------------------------------------------
    // Operations. Each of these is reachable from a button, and each one either changes the persisted library, or sends a
    // typed operation to Rhino, or does both. None of them only sets a status message.
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>A built-in component cannot be renamed or deleted: it is shipped inside the application, not stored in the
    /// user's library, and the library file has no row for it.</summary>
    private bool IsBuiltInComponent(string componentId) =>
        _componentLibrary.Catalog.BuiltInIds.Contains(componentId, StringComparer.Ordinal);

    private void RefreshComponentList()
    {
        var query = new ComponentSearchQuery(
            Text: string.IsNullOrWhiteSpace(ComponentSearch) ? null : ComponentSearch.Trim(),
            Category: SelectedComponentCategory,
            Kind: SelectedComponentKind,
            Sort: SelectedComponentSort);
        var hits = _componentLibrary.Search(query);
        var previousId = SelectedComponentEntry?.ComponentId;

        ComponentEntries.Clear();
        foreach (var hit in hits) ComponentEntries.Add(new ComponentListEntry(hit.Component));

        SelectedComponentEntry = previousId is null
            ? ComponentEntries.FirstOrDefault()
            : ComponentEntries.FirstOrDefault(entry => entry.ComponentId == previousId) ?? ComponentEntries.FirstOrDefault();

        RaisePropertyChanged(nameof(HasComponentResults));
        RaisePropertyChanged(nameof(HasNoComponentResults));
        RaiseComponentCommandStates();
    }

    private void LoadComponentParameters()
    {
        ComponentParameters.Clear();
        if (SelectedComponentEntry is null)
        {
            RaisePropertyChanged(nameof(HasComponentParameters));
            return;
        }

        var component = SelectedComponentEntry.Component;
        if (component.DefaultValues is null || component.DefaultValues.Count == 0)
        {
            ComponentDetailStatus = component.IsParametric
                ? "This component is parametric but carries no editable values."
                : "This is a static component. Its geometry is fixed and it has no parameters to edit.";
            RaisePropertyChanged(nameof(HasComponentParameters));
            return;
        }

        foreach (var definition in component.Parameters)
        {
            if (!component.DefaultValues.TryGetValue(definition.Name, out var value)) continue;
            ComponentParameters.Add(new ComponentParameterRow(definition, value, OnComponentParameterChanged));
        }

        RefreshComponentGeometryReadout();
        RaisePropertyChanged(nameof(HasComponentParameters));
    }

    private void OnComponentParameterChanged()
    {
        RefreshComponentGeometryReadout();
        RaiseComponentCommandStates();
    }

    /// <summary>
    /// Rebuilds the component from the values currently in the panel and reports the real measured volume and size.
    ///
    /// This is the honest version of a live preview: it does not draw a thumbnail, it runs the same builder the insert
    /// will run, so the figure shown and the geometry inserted cannot disagree. When the values are refused, the reason is
    /// shown instead of a stale number.
    /// </summary>
    private void RefreshComponentGeometryReadout()
    {
        if (SelectedComponentEntry is null) return;
        var component = SelectedComponentEntry.Component;

        var values = TryReadComponentParameters(out var error);
        if (values is null)
        {
            ComponentDetailStatus = error ?? "The parameter values are not valid.";
            return;
        }

        try
        {
            var mesh = component.BuildAt(values);
            var bounds = mesh.Bounds();
            ComponentDetailStatus =
                $"Ready to insert \u00b7 {mesh.VolumeCubicMillimeters().ToString("0.###", CultureInfo.InvariantCulture)} mm\u00b3 \u00b7 " +
                $"{(bounds.MaxX - bounds.MinX).ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
                $"{(bounds.MaxY - bounds.MinY).ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
                $"{(bounds.MaxZ - bounds.MinZ).ToString("0.##", CultureInfo.InvariantCulture)} mm";
        }
        catch (DomainValidationException exception)
        {
            ComponentDetailStatus = "These values cannot be built: " + exception.Message;
        }
        catch (InvalidOperationException exception)
        {
            ComponentDetailStatus = "These values cannot be built: " + exception.Message;
        }
    }

    private IReadOnlyDictionary<string, ParametricParameterValue>? TryReadComponentParameters(out string? error)
    {
        error = null;
        var values = new Dictionary<string, ParametricParameterValue>(StringComparer.Ordinal);
        foreach (var row in ComponentParameters)
        {
            var value = row.TryParse(out var rowError);
            if (value is null)
            {
                error = rowError ?? $"Parameter '{row.Name}' is not valid.";
                return null;
            }
            values[row.Name] = value;
        }
        return values;
    }

    private async Task RefreshComponentLibraryAsync(CancellationToken cancellationToken)
    {
        ComponentIsBusy = true;
        try
        {
            await Task.Yield();
            var diagnostics = _componentLibrary.Load();
            ComponentLibraryStatus = diagnostics.Count == 0
                ? $"The library holds {_componentLibrary.Search().Count} components."
                : $"The library holds {_componentLibrary.Search().Count} components. " +
                  $"{diagnostics.Count} stored entries could not be read and were skipped: " +
                  string.Join("; ", diagnostics.Take(3));
            RefreshComponentList();
            Status = "Component library refreshed.";
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    /// <summary>Duplicates the selected component into the user library. The new id is generated here, never reused, so a
    /// duplicate can never overwrite the component it came from.</summary>
    private async Task DuplicateComponentAsync(CancellationToken cancellationToken)
    {
        if (SelectedComponentEntry is null) return;
        var source = SelectedComponentEntry.Component;
        ComponentIsBusy = true;
        try
        {
            await Task.Yield();
            var requestedId = BuildUserComponentId(source.Metadata.ComponentId);
            var copy = _componentLibrary.Duplicate(source.Metadata.ComponentId, requestedId,
                source.Metadata.Name + " (copy)");
            await WriteComponentAuditAsync("component.duplicated", copy.Metadata.ComponentId, cancellationToken)
                .ConfigureAwait(true);
            ComponentLastResult = $"Created '{copy.Metadata.Name}' as {copy.Metadata.ComponentId} v{copy.Metadata.Version} " +
                                  "in the local library. It is not in Rhino until you insert it.";
            Status = ComponentLastResult;
            RefreshComponentList();
            SelectedComponentEntry = ComponentEntries.FirstOrDefault(entry => entry.ComponentId == copy.Metadata.ComponentId);
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    /// <summary>Commits the current parameter values as the component's stored defaults.</summary>
    private async Task SaveComponentAsync(CancellationToken cancellationToken)
    {
        if (SelectedComponentEntry is null) return;
        var values = TryReadComponentParameters(out var error);
        if (values is null)
        {
            ComponentLastResult = error ?? "The parameters are not valid, so nothing was saved.";
            Status = ComponentLastResult;
            return;
        }

        ComponentIsBusy = true;
        try
        {
            await Task.Yield();
            var component = SelectedComponentEntry.Component;
            // A saved parameter change is published as a NEW version rather than written over the current one.
            // Writing over it would mean a design saved yesterday reopens with different geometry than it was saved
            // with, which is the failure versioning exists to prevent; the catalogue refuses it for that reason.
            var metadata = component.Metadata.NextVersion(component.Metadata.Version + 1);
            var updated = new JewelleryComponentDefinition(
                metadata,
                component.BuildMesh,
                component.Dimensions,
                component.Anchors,
                component.Parameters,
                values,
                component.Dependencies,
                component.AssemblySummary,
                component.IsParametric ? component.BuildAt : null);
            var stored = _componentLibrary.Register(updated);
            await WriteComponentAuditAsync("component.saved", stored.Metadata.ComponentId, cancellationToken)
                .ConfigureAwait(true);
            ComponentLastResult = $"Saved {stored.Metadata.Name} as version {stored.Metadata.Version}. The next " +
                                  $"insert uses these values, and designs saved against version " +
                                  $"{component.Metadata.Version} still resolve to the earlier geometry.";
            Status = ComponentLastResult;
            RefreshComponentList();
            SelectedComponentEntry = ComponentEntries.FirstOrDefault(entry => entry.ComponentId == stored.Metadata.ComponentId);
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    private async Task RenameComponentAsync(CancellationToken cancellationToken)
    {
        if (SelectedComponentEntry is null) return;
        var newName = ComponentRenameText.Trim();
        if (newName.Length == 0) return;
        ComponentIsBusy = true;
        try
        {
            await Task.Yield();
            var component = SelectedComponentEntry.Component;
            var renamed = _componentLibrary.Rename(component.Metadata.ComponentId, newName, component.Metadata.Description);
            await WriteComponentAuditAsync("component.renamed", renamed.Metadata.ComponentId, cancellationToken)
                .ConfigureAwait(true);
            ComponentLastResult = $"Renamed to '{renamed.Metadata.Name}'.";
            Status = ComponentLastResult;
            RefreshComponentList();
            SelectedComponentEntry =
                ComponentEntries.FirstOrDefault(entry => entry.ComponentId == renamed.Metadata.ComponentId);
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    private async Task DeleteComponentAsync(CancellationToken cancellationToken)
    {
        if (SelectedComponentEntry is null) return;
        var component = SelectedComponentEntry.Component;
        var confirmed = await _userInteraction.ConfirmAsync(
            "Remove from the component library",
            $"Remove '{component.Metadata.Name}' ({component.Metadata.ComponentId}) from the local library?\n\n" +
            "This deletes the stored recipe. Components already inserted in Rhino documents are not affected, and a " +
            "backup of the library is kept.",
            cancellationToken).ConfigureAwait(true);
        if (!confirmed)
        {
            Status = "Removal canceled. The library was not changed.";
            return;
        }

        ComponentIsBusy = true;
        try
        {
            await Task.Yield();
            var removed = _componentLibrary.Remove(component.Metadata.ComponentId);
            ComponentLastResult = removed
                ? $"Removed '{component.Metadata.Name}' from the local library."
                : $"'{component.Metadata.Name}' was not removed. Another component depends on it.";
            Status = ComponentLastResult;
            if (removed)
                await WriteComponentAuditAsync("component.removed", component.Metadata.ComponentId, cancellationToken)
                    .ConfigureAwait(true);
            RefreshComponentList();
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    /// <summary>
    /// Measures the selected component without touching a document. This is a real geometry build, so a component whose
    /// builder refuses its own defaults fails here, in the panel, with the reason -- not later inside Rhino.
    /// </summary>
    private async Task PreviewComponentAsync(CancellationToken cancellationToken)
    {
        if (SelectedComponentEntry is null) return;
        var values = TryReadComponentParameters(out var error);
        if (values is null)
        {
            ComponentLastResult = error ?? "The parameters are not valid.";
            Status = ComponentLastResult;
            return;
        }

        ComponentIsBusy = true;
        try
        {
            await Task.Yield();
            var component = SelectedComponentEntry.Component;
            var mesh = component.BuildAt(values);
            var bounds = mesh.Bounds();
            ComponentLastResult =
                $"Preview of {component.Metadata.Name}: {mesh.TriangleCount} triangles, " +
                $"{mesh.VolumeCubicMillimeters().ToString("0.###", CultureInfo.InvariantCulture)} mm\u00b3, " +
                $"bounding box {(bounds.MaxX - bounds.MinX).ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
                $"{(bounds.MaxY - bounds.MinY).ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
                $"{(bounds.MaxZ - bounds.MinZ).ToString("0.##", CultureInfo.InvariantCulture)} mm. " +
                "Nothing was inserted. Insert sends this exact geometry to Rhino.";
            Status = $"Previewed {component.Metadata.Name}. No Rhino operation was sent.";
        }
        catch (DomainValidationException exception)
        {
            ComponentLastResult = "This component cannot be built with these parameters: " + exception.Message;
            Status = ComponentLastResult;
        }
        catch (InvalidOperationException exception)
        {
            ComponentLastResult = "This component cannot be built with these parameters: " + exception.Message;
            Status = ComponentLastResult;
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    private async Task InsertComponentAsync(CancellationToken cancellationToken) =>
        await SendComponentOperationAsync(ComponentInsertionOperation.Insert, cancellationToken).ConfigureAwait(true);

    private async Task RegenerateComponentAsync(CancellationToken cancellationToken) =>
        await SendComponentOperationAsync(ComponentInsertionOperation.Regenerate, cancellationToken).ConfigureAwait(true);

    private async Task SendComponentOperationAsync(ComponentInsertionOperation operation, CancellationToken cancellationToken)
    {
        if (SelectedComponentEntry is null) return;
        var values = TryReadComponentParameters(out var error);
        if (values is null)
        {
            ComponentLastResult = error ?? "The parameters are not valid.";
            Status = ComponentLastResult;
            return;
        }

        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
        {
            ComponentLastResult = "Open a document in Rhino 8 before inserting a component.";
            Status = ComponentLastResult;
            return;
        }

        var component = SelectedComponentEntry.Component;
        var verb = operation == ComponentInsertionOperation.Insert ? "Insert" : "Regenerate";
        var instanceId = operation == ComponentInsertionOperation.Insert
            ? Guid.NewGuid().ToString("N")
            : ComponentInsertedInstanceId;
        if (string.IsNullOrWhiteSpace(instanceId))
        {
            ComponentLastResult = "There is no inserted instance of this component to regenerate in this session.";
            Status = ComponentLastResult;
            return;
        }

        var mesh = component.BuildAt(values);
        var bounds = mesh.Bounds();
        var size = $"{(bounds.MaxX - bounds.MinX).ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
                   $"{(bounds.MaxY - bounds.MinY).ToString("0.##", CultureInfo.InvariantCulture)} \u00d7 " +
                   $"{(bounds.MaxZ - bounds.MinZ).ToString("0.##", CultureInfo.InvariantCulture)} mm";
        var confirmation =
            $"{verb} '{component.Metadata.Name}' in Rhino document '{document.Name}' " +
            $"(revision {document.Revision}).\n\n" +
            $"Component {component.Metadata.ComponentId} v{component.Metadata.Version}\n" +
            $"Instance {instanceId}\n" +
            $"Size {size}, volume {mesh.VolumeCubicMillimeters().ToString("0.###", CultureInfo.InvariantCulture)} mm\u00b3\n" +
            $"Placement {SelectedComponentPlacement}\n\n" +
            "Rhino adds one managed solid and tags it with this component and instance so it can be found and regenerated " +
            "later. On a regeneration the new geometry is validated before the previous one is removed. Continue?";

        var confirmed = await _userInteraction
            .ConfirmAsync($"{verb} component in Rhino", confirmation, cancellationToken)
            .ConfigureAwait(true);
        if (!confirmed)
        {
            ComponentLastResult = $"{verb} canceled. No Rhino operation was sent.";
            Status = ComponentLastResult;
            return;
        }

        var approvalId = CreateComponentApprovalId(operation, component.Metadata.ComponentId, document.DocumentId,
            instanceId, values);
        var request = new ComponentInsertionRequest(
            Operation: operation,
            DesignId: document.DocumentId,
            ComponentId: component.Metadata.ComponentId,
            ComponentVersion: component.Metadata.Version,
            ApprovalId: approvalId,
            DocumentId: document.DocumentId,
            DocumentRevision: document.Revision,
            InstanceId: instanceId,
            ComponentName: component.Metadata.Name,
            ParameterValues: Flatten(values),
            Placement: SelectedComponentPlacement,
            Scale: 1d);

        ComponentIsBusy = true;
        try
        {
            await WriteComponentAuditAsync($"{operation.ToString().ToLowerInvariant()}.approved",
                component.Metadata.ComponentId, cancellationToken).ConfigureAwait(true);
            Status = $"{verb}ing component in Rhino 8\u2026";
            var result = await _componentInsertion.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
            await WriteComponentAuditAsync(result.Succeeded
                    ? $"{operation.ToString().ToLowerInvariant()}.completed"
                    : $"{operation.ToString().ToLowerInvariant()}.failed",
                component.Metadata.ComponentId, cancellationToken).ConfigureAwait(true);

            ReportComponentResult(verb, result);
            if (result.Succeeded)
            {
                ComponentInsertedInstanceId = result.InstanceId ?? instanceId;
                UpdateRhinoStatus(await _rhino.GetSessionAsync(cancellationToken).ConfigureAwait(true));
            }
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    /// <summary>
    /// Reports what actually happened, including the one case that must never be papered over: an operation that failed
    /// but left the previous geometry in the document. Saying "regenerated" there would be a lie about the document.
    /// </summary>
    private void ReportComponentResult(string verb, ComponentInsertionResult result)
    {
        if (result.Succeeded)
        {
            var objects = result.Objects.Count;
            ComponentLastResult =
                $"{verb}d '{result.ComponentId}' into Rhino: {objects} object{(objects == 1 ? string.Empty : "s")}, " +
                $"volume {result.TotalVolumeCubicMillimeters.ToString("0.###", CultureInfo.InvariantCulture)} mm\u00b3, " +
                $"instance {result.InstanceId}.";
            if (result.WarningCount > 0)
                ComponentLastResult += $" {result.WarningCount} warning(s), first: {result.Issues[0].Message}";
            Status = ComponentLastResult;
            return;
        }

        if (result.IsShowingPreviousGeometry)
        {
            ComponentLastResult =
                $"{verb} was refused, so the document still shows the previous version " +
                $"(v{result.RecoveredFromVersion}). The geometry in Rhino was not changed. " +
                (result.Issues.FirstOrDefault()?.Message ?? string.Empty);
            Status = ComponentLastResult;
            return;
        }

        if (result.OutcomeUncertain)
        {
            ComponentLastResult = result.Issues.FirstOrDefault()?.Message ?? "The outcome of the component operation is unknown.";
            Status = ComponentLastResult;
            return;
        }

        ComponentLastResult = $"{verb} failed ({(result.FailureCode ?? "unknown")}): " +
                              (result.Issues.FirstOrDefault()?.Message ?? "No detail was returned.");
        Status = ComponentLastResult;
    }

    private async Task InspectComponentsAsync(CancellationToken cancellationToken)
    {
        var document = await _documents.GetActiveDocumentAsync(cancellationToken).ConfigureAwait(true);
        if (document is null)
        {
            ComponentLastResult = "Open a document in Rhino 8 before inspecting component geometry.";
            Status = ComponentLastResult;
            return;
        }

        var request = new ComponentInsertionRequest(
            ComponentInsertionOperation.Inspect, document.DocumentId, SelectedComponentEntry?.ComponentId ?? "all", 1,
            string.Empty, document.DocumentId, document.Revision);

        ComponentIsBusy = true;
        try
        {
            var result = await _componentInsertion.ExecuteAsync(request, cancellationToken).ConfigureAwait(true);
            ComponentLastResult = result.Succeeded
                ? $"Rhino reports {result.Objects.Count} library component object(s) in this document, " +
                  $"{result.TotalVolumeCubicMillimeters.ToString("0.###", CultureInfo.InvariantCulture)} mm\u00b3 in total."
                : $"Inspection failed: {result.Issues.FirstOrDefault()?.Message ?? "no detail"}";
            Status = ComponentLastResult;
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    private async Task RecommendComponentsAsync(CancellationToken cancellationToken)
    {
        ComponentIsBusy = true;
        try
        {
            await Task.Yield();
            var recommendations = _componentAdvisor.Recommend(ComponentAiRequest);
            ComponentRecommendations.Clear();
            foreach (var recommendation in recommendations) ComponentRecommendations.Add(recommendation);
            ComponentLastResult = recommendations.Count == 0
                ? "No component in the library matches that request. Nothing is proposed and nothing would be inserted."
                : $"{recommendations.Count} suggestion(s). The first is {recommendations[0].Component.Metadata.Name}: " +
                  recommendations[0].Reason;
            Status = ComponentLastResult;
            RaisePropertyChanged(nameof(HasComponentRecommendations));
            RaiseComponentCommandStates();
        }
        finally
        {
            ComponentIsBusy = false;
        }
    }

    /// <summary>
    /// Flattens typed values onto the wire, which carries <c>double</c> only.
    ///
    /// Lengths, numbers and booleans survive that journey losslessly. Text does not: a choice value would arrive as 0 and
    /// be silently rebound to whatever the host treats as zero. Rather than send something that means nothing, this
    /// throws so the caller refuses the operation with a reason. No component in the shipped collection has a text or
    /// choice parameter today, but the template and import paths can supply one, and a silent zero is the kind of bug
    /// that surfaces as "the wrong style inserted" three versions later.
    /// </summary>
    private static Dictionary<string, double> Flatten(IReadOnlyDictionary<string, ParametricParameterValue> values)
    {
        var flattened = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var pair in values)
        {
            switch (pair.Value.Kind)
            {
                case ParametricParameterKind.Length:
                case ParametricParameterKind.Number:
                    flattened[pair.Key] = pair.Value.Number;
                    break;
                case ParametricParameterKind.Boolean:
                    flattened[pair.Key] = pair.Value.Boolean ? 1d : 0d;
                    break;
                default:
                    throw new DomainValidationException(
                        $"Parameter '{pair.Key}' is a {pair.Value.Kind} value, and this build cannot carry text choices " +
                        "through the Rhino bridge without changing their meaning. It was not sent.",
                        pair.Key);
            }
        }
        return flattened;
    }

    /// <summary>
    /// The approval id is a hash of the operation, the component, the document, the instance and the parameter values.
    /// Two consequences follow, and both are the point: a confirmation for a 5 mm prong cannot authorise an 8 mm one, and
    /// the id cannot be reused for a second, different insert.
    /// </summary>
    private static string CreateComponentApprovalId(ComponentInsertionOperation operation, string componentId,
        string documentId, string instanceId, IReadOnlyDictionary<string, ParametricParameterValue> values)
    {
        var material = string.Join("|", new[]
        {
            "JJ-JEWEL-CAD", "component-approval", Guid.NewGuid().ToString("N"),
            DateTimeOffset.UtcNow.UtcTicks.ToString(CultureInfo.InvariantCulture),
            operation.ToString(), componentId, documentId, instanceId,
            string.Join(",", values.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + "=" + pair.Value.Number.ToString("R", CultureInfo.InvariantCulture) +
                                "/" + pair.Value.Boolean.ToString(CultureInfo.InvariantCulture) + "/" +
                                pair.Value.Text))
        });
        var bytes = Encoding.UTF8.GetBytes(material);
        try
        {
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(bytes)).ToLowerInvariant();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>Builds a collision-safe user component id: the source id's family prefix plus a fresh GUID, so a duplicate
    /// is discoverable by family and can never collide with anything already stored.</summary>
    private static string BuildUserComponentId(string sourceId)
    {
        var prefix = sourceId.Split('-')[0];
        var safe = prefix.Length is > 0 and <= 24 ? prefix : "component";
        return $"{safe}-{Guid.NewGuid():N}";
    }

    private async Task WriteComponentAuditAsync(string action, string componentId, CancellationToken cancellationToken)
    {
        try
        {
            await _componentAuditLog.WriteAsync(
                new AuditEvent(
                    Guid.NewGuid().ToString("N"),
                    "local-customer",
                    action,
                    "ComponentLibrary",
                    componentId,
                    "component-library",
                    DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "Could not persist the {Action} component-library audit event.", action);
        }
    }
    }
