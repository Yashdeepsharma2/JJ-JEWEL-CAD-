using System.IO;
using System.Collections.ObjectModel;
using JJ.JewelCad.Domain.Projects;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Presentation;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
    private bool CanUseLocalProjects => IsPlanningInputEnabled && !HasRunningOperation;
    private bool IsLocalProjectBusy => (UnlinkLocalAssetCommand?.IsRunning ?? false) || (SaveProjectConversationCommand?.IsRunning ?? false) || (BrowseLocalProjectsCommand?.IsRunning ?? false) || (DuplicateLocalProjectCommand?.IsRunning ?? false) || (RelinkLocalDocumentCommand?.IsRunning ?? false) || (AssociateLocalAssetCommand?.IsRunning ?? false) || (CreateLocalProjectCommand?.IsRunning ?? false) || (LoadLocalProjectCommand?.IsRunning ?? false) || (SaveLocalProjectCommand?.IsRunning ?? false) || (BackupLocalProjectCommand?.IsRunning ?? false) || (RestoreLocalProjectCommand?.IsRunning ?? false);
    private CadProject? _localProject;
    private string? _localProjectPath, _localProjectHash;
    private string _localProjectName = string.Empty, _localProjectSummary = "No project metadata loaded. Local-only by default; no automatic cloud sync or document switch.";
    private bool _localProjectArchived;
    public string LocalProjectName { get => _localProjectName; set => SetProperty(ref _localProjectName, value ?? string.Empty); }
    public bool LocalProjectArchived { get => _localProjectArchived; set => SetProperty(ref _localProjectArchived, value); }
    public string LocalProjectSummary { get => _localProjectSummary; private set => SetProperty(ref _localProjectSummary, value); }
    public AsyncRelayCommand CreateLocalProjectCommand { get; private set; } = null!;
    public AsyncRelayCommand LoadLocalProjectCommand { get; private set; } = null!;
    public AsyncRelayCommand SaveLocalProjectCommand { get; private set; } = null!;
    public AsyncRelayCommand BackupLocalProjectCommand { get; private set; } = null!;
    public AsyncRelayCommand RestoreLocalProjectCommand { get; private set; } = null!;
    public ObservableCollection<LocalProjectEntry> LocalProjectResults { get; } = new();
    public LocalProjectEntry? SelectedLocalProject { get; set; }
    private string _localProjectSearch = string.Empty;
    public string LocalProjectSearch { get => _localProjectSearch; set => SetProperty(ref _localProjectSearch, value ?? string.Empty); }
    public bool IncludeArchivedProjects { get; set; }
    public ProjectAssetKind[] LocalAssetKinds { get; } = new[] { ProjectAssetKind.ReferenceDocument, ProjectAssetKind.Conversation, ProjectAssetKind.DesignPlan, ProjectAssetKind.Other };
    public ProjectAssetKind SelectedLocalAssetKind { get; set; } = ProjectAssetKind.ReferenceDocument;
    public AsyncRelayCommand SaveProjectConversationCommand { get; private set; } = null!;
    public AsyncRelayCommand BrowseLocalProjectsCommand { get; private set; } = null!;
    public AsyncRelayCommand DuplicateLocalProjectCommand { get; private set; } = null!;
    public AsyncRelayCommand RelinkLocalDocumentCommand { get; private set; } = null!;
    public AsyncRelayCommand AssociateLocalAssetCommand { get; private set; } = null!;
    public AsyncRelayCommand UnlinkLocalAssetCommand { get; private set; } = null!;
    public RelayCommand ClearLocalProjectSessionCommand { get; private set; } = null!;
    public ObservableCollection<ProjectAssetReference> LinkedLocalAssets { get; } = new();
    private ProjectAssetReference? _selectedLinkedLocalAsset;
    public ProjectAssetReference? SelectedLinkedLocalAsset
    {
        get => _selectedLinkedLocalAsset;
        set { if (SetProperty(ref _selectedLinkedLocalAsset, value)) UnlinkLocalAssetCommand?.RaiseCanExecuteChanged(); }
    }

    public RelayCommand LoadSelectedLocalProjectCommand { get; private set; } = null!;
    public RelayCommand CancelLocalProjectCommand { get; private set; } = null!;
    private LocalProjectEntry CurrentLocalEntry() => new(_localProjectPath ?? throw new InvalidOperationException("Load a project."), _localProject ?? throw new InvalidOperationException("Load a project."), _localProjectHash!);
    private void Adopt(LocalProjectEntry entry) => AdoptLocalProject(entry.MetadataPath, entry.Project, entry.Sha256);
    private void InitializeProjects()
    {
        UnlinkLocalAssetCommand = new AsyncRelayCommand(UnlinkLocalAssetAsync, () => CanUseLocalProjects && _localProject is { Archived: false } && SelectedLinkedLocalAsset is not null);
        ClearLocalProjectSessionCommand = new RelayCommand(ClearLocalProjectSession, () => CanUseLocalProjects);
        SaveProjectConversationCommand = new AsyncRelayCommand(SaveProjectConversationAsync, () => CanUseLocalProjects && _localProject is not null);
        BrowseLocalProjectsCommand = new AsyncRelayCommand(BrowseLocalProjectsAsync, () => CanUseLocalProjects);
        DuplicateLocalProjectCommand = new AsyncRelayCommand(DuplicateLocalProjectAsync, () => CanUseLocalProjects && _localProject is not null);
        RelinkLocalDocumentCommand = new AsyncRelayCommand(RelinkLocalDocumentAsync, () => CanUseLocalProjects && _localProject is not null);
        AssociateLocalAssetCommand = new AsyncRelayCommand(AssociateLocalAssetAsync, () => CanUseLocalProjects && _localProject is not null);
        LoadSelectedLocalProjectCommand = new RelayCommand(() =>
        {
            try { if (SelectedLocalProject is not null && ConfirmProjectSwitch()) Adopt(ProjectWorkspaceStore.Read(SelectedLocalProject.MetadataPath, LocalProjectOwner())); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or JJ.JewelCad.Domain.DomainValidationException) { ReportFailure(e, "Project selection refused. Reload actual same-machine metadata; no document opened."); }
        }, () => CanUseLocalProjects);
        CancelLocalProjectCommand = new RelayCommand(() =>
        {
            foreach (var command in LocalProjectCommands) command.Cancel();
            LocalProjectSummary = "Cancellation requested. No success assumed; inspect destination. Failed staging directories stay quarantined, never auto-opened or recursively deleted.";
        });
        CreateLocalProjectCommand = new AsyncRelayCommand(CreateLocalProjectAsync, () => CanUseLocalProjects);
        LoadLocalProjectCommand = new AsyncRelayCommand(LoadLocalProjectAsync, () => CanUseLocalProjects);
        SaveLocalProjectCommand = new AsyncRelayCommand(SaveLocalProjectAsync, () => CanUseLocalProjects && _localProject is not null);
        BackupLocalProjectCommand = new AsyncRelayCommand(BackupLocalProjectAsync, () => CanUseLocalProjects && _localProject is not null);
        RestoreLocalProjectCommand = new AsyncRelayCommand(RestoreLocalProjectAsync, () => CanUseLocalProjects && _localProject is not null);
        foreach (var command in LocalProjectCommands)
            command.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Local project operation refused/failed. Reload stale metadata, verify linked files and choose a new backup/restore folder. No CAD opened/replaced or cloud upload attempted.");
    }
    private IEnumerable<AsyncRelayCommand> LocalProjectCommands => new[] { CreateLocalProjectCommand, LoadLocalProjectCommand, SaveLocalProjectCommand, BackupLocalProjectCommand, RestoreLocalProjectCommand, SaveProjectConversationCommand, BrowseLocalProjectsCommand, DuplicateLocalProjectCommand, RelinkLocalDocumentCommand, AssociateLocalAssetCommand, UnlinkLocalAssetCommand };
    private string LocalProjectOwner() => _machineLicensing.MachineId ?? throw new InvalidOperationException("Actual machine identity unavailable; no anonymous/synthetic owner substituted.");
    private void AdoptLocalProject(string path, CadProject project, string hash)
    {
        if (project.OwnerId != LocalProjectOwner()) throw new UnauthorizedAccessException("Project belongs to a different recorded machine. No automatic adoption.");
        var switchProject = _localProject is null || _localProject.Id != project.Id || !string.Equals(_localProjectPath, path, StringComparison.OrdinalIgnoreCase);
        if (switchProject) ResetForProjectSwitch(); // Never carry private old-project prompt/images/conversation into another project.
        _localProject = project; _localProjectPath = path; _localProjectHash = hash;
        SelectedLinkedLocalAsset = null; LinkedLocalAssets.Clear();
        foreach (var asset in project.Assets) LinkedLocalAssets.Add(asset);
        LocalProjectName = project.Name; LocalProjectArchived = project.Archived;
        var root = Path.GetDirectoryName(path)!;
        var missing = new[] { project.DocumentPath }.Concat(project.Assets.Where(a => a.Required).Select(a => a.RelativePath)).Where(p => !File.Exists(Path.Combine(root, p))).ToArray();
        LocalProjectSummary = $"Local project {project.Id}; {project.Name}; archived: {project.Archived}; required missing files: {missing.Length}.\n{string.Join("\n", missing)}\nMetadata hash: {hash}. Existence is not CAD validity. Project load never opens a document, restores approval or uploads private files.";
        LocalProjectSummary += $"\nLinked assets ({project.Assets.Count}):\n" + string.Join("\n", project.Assets.Take(32).Select(a => $"{a.Kind}: {a.RelativePath}")) + (project.Assets.Count > 32 ? "\nMore links retained in project metadata." : "");
        CurrentPlan = null; ApprovalConfirmed = false; HasAiConsent = false;
        RaisePlanningCommands();
    }
    private async Task CreateLocalProjectAsync(CancellationToken token)
    {
        if (!ConfirmProjectSwitch()) return;
        var owner = LocalProjectOwner();
        var picker = new OpenFileDialog { Title = "Associate an existing saved Rhino document; original remains unchanged", Filter = "Rhino document (*.3dm)|*.3dm", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        ProjectWorkspaceStore.RelativeExistingFile(Path.GetDirectoryName(picker.FileName)!, picker.FileName);
        var now = DateTimeOffset.UtcNow;
        var project = new CadProject(Guid.NewGuid(), owner, LocalProjectName, Path.GetFileName(picker.FileName), now, now, JewelleryCategory.Custom, customCategoryName: "User-defined jewellery");
        var path = Path.Combine(Path.GetDirectoryName(picker.FileName)!, ProjectMetadataFile.FileName);
        await Task.Run(() => ProjectMetadataFile.Create(path, project), token).ConfigureAwait(true);
        AdoptLocalProject(path, project, ProjectMetadataFile.Fingerprint(path));
    }
    private async Task LoadLocalProjectAsync(CancellationToken token)
    {
        if (!ConfirmProjectSwitch()) return;
        var picker = new OpenFileDialog { Title = "Load private local project metadata (not CAD restore)", Filter = "Project metadata (*.json)|*.json", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        var owner = LocalProjectOwner();
        var loaded = await Task.Run(() => ProjectWorkspaceStore.Read(picker.FileName, owner), token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested(); Adopt(loaded);
    }
    private async Task SaveLocalProjectAsync(CancellationToken token)
    {
        var original = _localProject ?? throw new InvalidOperationException("Load a project.");
        var path = _localProjectPath!; var hash = _localProjectHash!;
        var replacement = new CadProject(original.Id, original.OwnerId, LocalProjectName, original.DocumentPath, original.CreatedAt, DateTimeOffset.UtcNow,
            original.Category, original.Description, original.Tags, original.Assets, original.ClientReference, original.Collection, LocalProjectArchived, original.CustomCategoryName);
        await Task.Run(() => ProjectMetadataFile.Update(path, hash, replacement), token).ConfigureAwait(true);
        AdoptLocalProject(path, replacement, ProjectMetadataFile.Fingerprint(path));
    }
    private async Task BackupLocalProjectAsync(CancellationToken token)
    {
        var current = ProjectWorkspaceStore.Unchanged(CurrentLocalEntry(), LocalProjectOwner());
        var project = current.Project; var owner = LocalProjectOwner();
        if (System.Windows.MessageBox.Show("Save and CLOSE the associated Rhino document and linked asset writers first. This copies quiesced files only; it cannot save or lock a live Rhino document. Continue?", "Closed-file backup only", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
        var picker = new OpenFolderDialog { Title = "Choose parent for a NEW immutable backup directory" };
        if (picker.ShowDialog() != true) return;
        var target = Path.Combine(picker.FolderName, "jj-backup-" + Guid.NewGuid().ToString("N")); ProjectWorkspaceStore.Unchanged(current, LocalProjectOwner());
        var report = await Task.Run(() => new ProjectSnapshotStore().Create(current, owner, target, project.Name, token), token).ConfigureAwait(true);
        LocalProjectSummary = $"Closed-file backup published: {target}; {report.Files.Length} files with hashes. Byte preservation only, not licensed Rhino reopen/Undo/manufacturing evidence.";
    }
    private async Task RestoreLocalProjectAsync(CancellationToken token)
    {
        var project = _localProject ?? throw new InvalidOperationException("Load a project.");
        var source = new OpenFolderDialog { Title = "Select immutable backup folder to VERIFY and restore as a separate copy" };
        if (source.ShowDialog() != true) return;
        var parent = new OpenFolderDialog { Title = "Choose parent for a NEW restored project copy; existing documents remain unchanged" };
        if (parent.ShowDialog() != true) return;
        var destination = Path.Combine(parent.FolderName, "jj-restored-" + Guid.NewGuid().ToString("N"));
        await Task.Run(() => new ProjectSnapshotStore().RestoreCopy(source.FolderName, destination, project.Id, token), token).ConfigureAwait(true);
        LocalProjectSummary = $"Verified byte-copy restored to NEW folder {destination}. No active document replaced/opened, identity transferred, cloud sync or plan approval restored. Open and inspect the .3dm explicitly in Rhino.";
    }
    private async Task BrowseLocalProjectsAsync(CancellationToken token)
    {
        var owner = LocalProjectOwner();
        var picker = new OpenFolderDialog { Title = "Search selected directory and up to 256 immediate child folders only" };
        if (picker.ShowDialog() != true) return;
        var query = new ProjectQuery(owner) { Search = LocalProjectSearch, IncludeArchived = IncludeArchivedProjects };
        var scan = await Task.Run(() => ProjectWorkspaceStore.Scan(picker.FolderName, query, token), token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested(); LocalProjectResults.Clear(); SelectedLocalProject = null;
        foreach (var entry in scan.Entries) LocalProjectResults.Add(entry);
        LocalProjectSummary = $"Found {scan.Entries.Length} actual same-machine projects. Refused/ambiguous: {scan.Refused}; directory limit reached: {scan.Truncated}. No recursive scan, document switch, provider call or upload. Duplicate IDs are excluded; use Independent duplicate instead of copying metadata.";
    }
    private async Task DuplicateLocalProjectAsync(CancellationToken token)
    {
        if (!ConfirmProjectSwitch()) return;
        var source = CurrentLocalEntry(); var owner = LocalProjectOwner(); var name = LocalProjectName;
        if (System.Windows.MessageBox.Show("Save and CLOSE Rhino and linked file writers first. Duplicate all linked files into a NEW project with a NEW ID? Original remains unchanged; copied plans/conversations are untrusted files, not approval or replay.", "Independent closed-file duplicate", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
        var picker = new OpenFolderDialog { Title = "Parent for NEW independent project directory" };
        if (picker.ShowDialog() != true) return;
        var destination = Path.Combine(picker.FolderName, "jj-project-" + Guid.NewGuid().ToString("N"));
        await Task.Run(() => new ProjectSnapshotStore().Duplicate(source, owner, destination, name, token), token).ConfigureAwait(true);
        Adopt(ProjectWorkspaceStore.Read(Path.Combine(destination, ProjectMetadataFile.FileName), owner));
        LocalProjectSummary += "\nIndependent byte-copy created. Inspect .3dm explicitly; no native validity/reopen or manufacturing certification implied.";
    }
    private async Task RelinkLocalDocumentAsync(CancellationToken token)
    {
        var entry = CurrentLocalEntry(); var owner = LocalProjectOwner();
        var picker = new OpenFileDialog { Title = "Relink a moved/saved .3dm INSIDE this project folder; no files moved", Filter = "Rhino document (*.3dm)|*.3dm", CheckFileExists = true, InitialDirectory = Path.GetDirectoryName(entry.MetadataPath) };
        if (picker.ShowDialog() != true) return;
        var updated = await Task.Run(() => ProjectWorkspaceStore.RelinkDocument(entry, owner, picker.FileName), token).ConfigureAwait(true);
        Adopt(updated);
    }
    private async Task AssociateLocalAssetAsync(CancellationToken token)
    {
        var entry = CurrentLocalEntry(); var owner = LocalProjectOwner(); var kind = SelectedLocalAssetKind;
        var picker = new OpenFileDialog { Title = "Associate existing file INSIDE this project folder; no upload, import, replay or approval", Filter = "Local reference files (*.*)|*.*", CheckFileExists = true, InitialDirectory = Path.GetDirectoryName(entry.MetadataPath) };
        if (picker.ShowDialog() != true) return;
        var updated = await Task.Run(() => ProjectWorkspaceStore.Associate(entry, owner, picker.FileName, kind), token).ConfigureAwait(true);
        Adopt(updated);
    }

    private async Task UnlinkLocalAssetAsync(CancellationToken token)
    {
        var entry = CurrentLocalEntry(); var owner = LocalProjectOwner();
        var selected = SelectedLinkedLocalAsset ?? throw new InvalidOperationException("Select an asset link.");
        if (System.Windows.MessageBox.Show($"Remove only the selected {selected.Kind} metadata link?\n{selected.RelativePath}\nOriginal file, native document, backups and provider copies remain unchanged. Required-file tracking for this link stops. Separately attached session inputs are not removed. No disk deletion or secure erase.", "Unlink metadata only", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
        var updated = await Task.Run(() => ProjectWorkspaceStore.Unlink(entry, owner, selected.Id, token), token).ConfigureAwait(true);
        Adopt(updated);
        // Do not leave an older search observation selectable after our metadata mutation.
        LocalProjectResults.Clear(); SelectedLocalProject = null; RaisePropertyChanged(nameof(SelectedLocalProject));
        LocalProjectSummary += "\nSelected link removed. Source bytes and backups remain; this is not file deletion or provider recall. A completed metadata write is not undone by a later cancellation.";
    }
    private void ClearLocalProjectSession()
    {
        if (!CanUseLocalProjects) return;
        if (System.Windows.MessageBox.Show("Clear the loaded project and search results from this UI session, together with prompt, conversation, attachments, findings, plan and consent? Export/save first if needed. Files, backups, credentials, machine binding, journal and active Rhino document are NOT deleted or changed. Memory/native/clipboard copies are not securely erased.", "Clear private UI session", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
        ResetForProjectSwitch();
        _localProject = null; _localProjectPath = null; _localProjectHash = null;
        SelectedLinkedLocalAsset = null; LinkedLocalAssets.Clear();
        LocalProjectResults.Clear(); SelectedLocalProject = null; RaisePropertyChanged(nameof(SelectedLocalProject));
        LocalProjectName = string.Empty; LocalProjectArchived = false; LocalProjectSearch = string.Empty;
        IncludeArchivedProjects = false; RaisePropertyChanged(nameof(IncludeArchivedProjects));
        LocalProjectSummary = "Private UI session cleared. Files, backups, credentials, machine identity, journals and active Rhino document remain unchanged. No secure erase or provider recall.";
        RaisePlanningCommands();
    }

    private void ResetForProjectSwitch()
    {
        StartNewConversation();
        BriefMetal = BriefSize = BriefStones = BriefSetting = BriefFreeText = string.Empty;
        InvalidateBrief(); RingDimensionSource = string.Empty; InvalidateRingWorkflow();
        ResetPlanEditor(); _responseDisplayRequest = Guid.NewGuid(); _responseDisplayCharacters = 0;
        PlanResponsePreview = "New private project session; no retained provider stream/context or approval restored.";
        PlanExecutionProgressText = "Project metadata switched only. Active Rhino document/earlier native outcomes unchanged; reconcile through retained attempt history.";
        _reviewedExecutionHistory = null;
        ExecutionHistorySummary = "No retained attempt selected for this project session. History is not checkpoint/restore authority.";
        ExportExecutionHistoryCommand.RaiseCanExecuteChanged();
    }
    private bool ConfirmProjectSwitch() => System.Windows.MessageBox.Show("Loading a different project starts a fresh private planning session. Existing prompt, displayed conversation, attachments, findings, plan and consent will be cleared on success. Export/save the conversation first if needed. No active Rhino document is switched. Continue?", "Confirm local project switch", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) == System.Windows.MessageBoxResult.Yes;
    private async Task SaveProjectConversationAsync(CancellationToken token)
    {
        var entry = CurrentLocalEntry(); var owner = LocalProjectOwner();
        var bytes = System.Text.Encoding.UTF8.GetBytes(ExportSessionHistoryJson());
        _ = ConversationHistoryFile.Read(bytes);
        if (System.Windows.MessageBox.Show("Save the displayed conversation as a NEW plaintext file inside this trusted private project folder? May contain private design text; attachments/credentials excluded. It is historical display only, not CAD/approval/provider authority. No upload or automatic restore.", "Private local transcript", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
        var updated = await Task.Run(() => ProjectWorkspaceStore.SaveConversation(entry, owner, bytes, token), token).ConfigureAwait(true);
        Adopt(updated);
        LocalProjectSummary += "\nDisplayed transcript saved and linked locally. Interrupted metadata publication may leave an unassociated transcript; inspect the project folder rather than assuming no file was written.";
    }

}
