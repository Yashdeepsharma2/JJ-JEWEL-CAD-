using System.IO;
using JJ.JewelCad.Domain.Projects;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Presentation;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
    private bool IsLocalProjectBusy => (CreateLocalProjectCommand?.IsRunning ?? false) || (LoadLocalProjectCommand?.IsRunning ?? false) || (SaveLocalProjectCommand?.IsRunning ?? false) || (BackupLocalProjectCommand?.IsRunning ?? false) || (RestoreLocalProjectCommand?.IsRunning ?? false);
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
    private void InitializeProjects()
    {
        CreateLocalProjectCommand = new AsyncRelayCommand(CreateLocalProjectAsync, () => IsPlanningInputEnabled);
        LoadLocalProjectCommand = new AsyncRelayCommand(LoadLocalProjectAsync, () => IsPlanningInputEnabled);
        SaveLocalProjectCommand = new AsyncRelayCommand(SaveLocalProjectAsync, () => IsPlanningInputEnabled && _localProject is not null);
        BackupLocalProjectCommand = new AsyncRelayCommand(BackupLocalProjectAsync, () => IsPlanningInputEnabled && _localProject is not null);
        RestoreLocalProjectCommand = new AsyncRelayCommand(RestoreLocalProjectAsync, () => IsPlanningInputEnabled && _localProject is not null);
        foreach (var command in new[] { CreateLocalProjectCommand, LoadLocalProjectCommand, SaveLocalProjectCommand, BackupLocalProjectCommand, RestoreLocalProjectCommand })
            command.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Local project operation refused/failed. Reload stale metadata, verify linked files and choose a new backup/restore folder. No CAD opened/replaced or cloud upload attempted.");
    }
    private string LocalProjectOwner() => _machineLicensing.MachineId ?? throw new InvalidOperationException("Actual machine identity unavailable; no anonymous/synthetic owner substituted.");
    private void AdoptLocalProject(string path, CadProject project, string hash)
    {
        if (project.OwnerId != LocalProjectOwner()) throw new UnauthorizedAccessException("Project belongs to a different recorded machine. No automatic adoption.");
        _localProject = project; _localProjectPath = path; _localProjectHash = hash;
        LocalProjectName = project.Name; LocalProjectArchived = project.Archived;
        var root = Path.GetDirectoryName(path)!;
        var missing = new[] { project.DocumentPath }.Concat(project.Assets.Where(a => a.Required).Select(a => a.RelativePath)).Where(p => !File.Exists(Path.Combine(root, p))).ToArray();
        LocalProjectSummary = $"Local project {project.Id}; {project.Name}; archived: {project.Archived}; required missing files: {missing.Length}.\n{string.Join("\n", missing)}\nMetadata hash: {hash}. Existence is not CAD validity. Project load never opens a document, restores approval or uploads private files.";
        CurrentPlan = null; ApprovalConfirmed = false; HasAiConsent = false;
        RaisePlanningCommands();
    }
    private async Task CreateLocalProjectAsync(CancellationToken token)
    {
        var owner = LocalProjectOwner();
        var picker = new OpenFileDialog { Title = "Associate an existing saved Rhino document; original remains unchanged", Filter = "Rhino document (*.3dm)|*.3dm", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        var now = DateTimeOffset.UtcNow;
        var project = new CadProject(Guid.NewGuid(), owner, LocalProjectName, Path.GetFileName(picker.FileName), now, now, JewelleryCategory.Custom, customCategoryName: "User-defined jewellery");
        var path = Path.Combine(Path.GetDirectoryName(picker.FileName)!, ProjectMetadataFile.FileName);
        await Task.Run(() => ProjectMetadataFile.Create(path, project), token).ConfigureAwait(true);
        AdoptLocalProject(path, project, ProjectMetadataFile.Fingerprint(path));
    }
    private async Task LoadLocalProjectAsync(CancellationToken token)
    {
        var picker = new OpenFileDialog { Title = "Load private local project metadata (not CAD restore)", Filter = "Project metadata (*.json)|*.json", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        var loaded = await Task.Run(() => { var hash = ProjectMetadataFile.Fingerprint(picker.FileName); var project = ProjectMetadataFile.Load(picker.FileName); if (hash != ProjectMetadataFile.Fingerprint(picker.FileName)) throw new IOException("Project changed while loading."); return (project, hash); }, token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested(); AdoptLocalProject(picker.FileName, loaded.project, loaded.hash);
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
        var project = _localProject ?? throw new InvalidOperationException("Load a project.");
        if (System.Windows.MessageBox.Show("Save and CLOSE the associated Rhino document and linked asset writers first. This copies quiesced files only; it cannot save or lock a live Rhino document. Continue?", "Closed-file backup only", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
        var picker = new OpenFolderDialog { Title = "Choose parent for a NEW immutable backup directory" };
        if (picker.ShowDialog() != true) return;
        var target = Path.Combine(picker.FolderName, "jj-backup-" + Guid.NewGuid().ToString("N")); var source = Path.GetDirectoryName(_localProjectPath!)!;
        var report = await Task.Run(() => new ProjectSnapshotStore().Create(source, project, target, project.Name), token).ConfigureAwait(true);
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
        await Task.Run(() => new ProjectSnapshotStore().RestoreCopy(source.FolderName, destination, project.Id), token).ConfigureAwait(true);
        LocalProjectSummary = $"Verified byte-copy restored to NEW folder {destination}. No active document replaced/opened, identity transferred, cloud sync or plan approval restored. Open and inspect the .3dm explicitly in Rhino.";
    }
}
