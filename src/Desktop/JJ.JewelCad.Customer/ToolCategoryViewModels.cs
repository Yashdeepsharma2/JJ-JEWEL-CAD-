using System.Windows.Input;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

public sealed class ToolCategoryViewModel : ObservableObject
{
    private bool _isExpanded;
    private bool _isVisible = true;

    public ToolCategoryViewModel(string name, string description, IEnumerable<ToolItemViewModel> tools, bool isExpanded = false)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A category name is required.", nameof(name)) : name;
        Description = description ?? string.Empty;
        Tools = (tools ?? throw new ArgumentNullException(nameof(tools))).ToArray();
        _isExpanded = isExpanded;
    }

    public string Name { get; }
    public string Description { get; }
    public IReadOnlyList<ToolItemViewModel> Tools { get; }
    public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }
    public bool IsVisible { get => _isVisible; private set => SetProperty(ref _isVisible, value); }

    public void ApplyFilter(string? searchText)
    {
        var query = searchText?.Trim() ?? string.Empty;
        var categoryMatches = query.Length == 0 ||
            Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            Description.Contains(query, StringComparison.CurrentCultureIgnoreCase);

        var anyToolVisible = false;
        foreach (var tool in Tools)
        {
            var visible = categoryMatches || tool.Matches(query);
            tool.SetVisible(visible);
            anyToolVisible |= visible;
        }

        IsVisible = categoryMatches || anyToolVisible;
        if (query.Length > 0 && IsVisible) IsExpanded = true;
    }
}

public sealed class ToolItemViewModel : ObservableObject
{
    private bool _isVisible = true;

    public ToolItemViewModel(
        string name,
        string description,
        string searchTerms,
        ICommand? command = null,
        string? unavailableReason = null)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A tool name is required.", nameof(name)) : name;
        Description = description ?? string.Empty;
        SearchTerms = searchTerms ?? string.Empty;
        Command = command;
        UnavailableReason = unavailableReason;
        if (Command is not null) Command.CanExecuteChanged += OnCanExecuteChanged;
    }

    public string Name { get; }
    public string Description { get; }
    public string SearchTerms { get; }
    public ICommand? Command { get; }
    public string? UnavailableReason { get; }
    public bool IsVisible { get => _isVisible; private set => SetProperty(ref _isVisible, value); }
    public bool IsEnabled => Command?.CanExecute(null) ?? false;
    public bool IsImplemented => Command is not null;
    public string AvailabilityText => IsImplemented ? Description : UnavailableReason ?? "Not implemented";

    public bool Matches(string query) => query.Length == 0 ||
        Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        Description.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
        SearchTerms.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    internal void SetVisible(bool isVisible) => IsVisible = isVisible;

    private void OnCanExecuteChanged(object? sender, EventArgs e) => RaisePropertyChanged(nameof(IsEnabled));
}
