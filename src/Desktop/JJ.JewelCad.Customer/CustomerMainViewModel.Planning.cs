using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Execution;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Presentation;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
    private Guid _responseDisplayRequest;
    private int _responseDisplayCharacters;
    private string _planResponsePreview = "No provider stream received. Streaming requires explicit provider configuration; text is never approval or execution status.";
    public string PlanResponsePreview { get => _planResponsePreview; private set => SetProperty(ref _planResponsePreview, value); }
    private string _planEditorJson = string.Empty;
    private string _planExecutionProgress = "No plan execution in this session. Typed edits never execute scripts.";
    private PlanExecutionControl? _executionControl;
    private bool _planEditorDirty;
    public string PlanEditorJson
    {
        get => _planEditorJson;
        set { if (SetProperty(ref _planEditorJson, value ?? string.Empty)) { _planEditorDirty = true; ApprovalConfirmed = false; ExecuteApprovedCommand.RaiseCanExecuteChanged(); } }
    }
    private void ResetPlanEditor()
    {
        _planEditorDirty = false;
        SetProperty(ref _planEditorJson, string.Empty, nameof(PlanEditorJson));
    }
    public string PlanExecutionProgressText { get => _planExecutionProgress; private set => SetProperty(ref _planExecutionProgress, value); }
    public RelayCommand LoadPlanEditorCommand { get; private set; } = null!;
    public AsyncRelayCommand ApplyPlanEditsCommand { get; private set; } = null!;
    public RelayCommand RejectPlanCommand { get; private set; } = null!;
    public RelayCommand PausePlanCommand { get; private set; } = null!;
    public RelayCommand ResumePlanCommand { get; private set; } = null!;
    private void InitializePlanning()
    {
        InitializeHistory();
        InitializeRingSizeReview();
        LoadPlanEditorCommand = new RelayCommand(LoadPlanEditor, () => IsPlanningInputEnabled && CurrentPlan is not null);
        ApplyPlanEditsCommand = new AsyncRelayCommand(ApplyPlanEditsAsync, () => IsPlanningInputEnabled && CurrentPlan is not null);
        ApplyPlanEditsCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Typed plan edit refused. Keep explicit point/sphere fields and valid dependencies. Unknown tools/code/scripts and stale contexts cannot be adopted.");
        RejectPlanCommand = new RelayCommand(() => { CurrentPlan = null; ApprovalConfirmed = false; PlanEditorJson = string.Empty; PlanPreview = "Plan rejected locally. Nothing was executed or rolled back."; }, () => IsPlanningInputEnabled && CurrentPlan is not null);
        PausePlanCommand = new RelayCommand(() => { _executionControl?.RequestPause(); PlanExecutionProgressText = "Pause requested—will stop only between typed steps, not inside a native mutation. Prior geometry remains."; RaisePlanningCommands(); }, () => ExecuteApprovedCommand.IsRunning && _executionControl is not null && !_executionControl.PauseRequested);
        ResumePlanCommand = new RelayCommand(() => { _executionControl?.Resume(); RaisePlanningCommands(); }, () => ExecuteApprovedCommand.IsRunning && _executionControl?.PauseRequested == true);
    }
    private void RaisePlanningCommands()
    {
        ReviewLocalProjectLinksCommand?.RaiseCanExecuteChanged(); ToggleLocalAssetRequiredCommand?.RaiseCanExecuteChanged(); RelinkLocalAssetCommand?.RaiseCanExecuteChanged(); UnlinkLocalAssetCommand?.RaiseCanExecuteChanged(); ClearLocalProjectSessionCommand?.RaiseCanExecuteChanged();
        SaveProjectConversationCommand?.RaiseCanExecuteChanged(); BrowseLocalProjectsCommand?.RaiseCanExecuteChanged(); DuplicateLocalProjectCommand?.RaiseCanExecuteChanged(); RelinkLocalDocumentCommand?.RaiseCanExecuteChanged(); AssociateLocalAssetCommand?.RaiseCanExecuteChanged(); LoadSelectedLocalProjectCommand?.RaiseCanExecuteChanged();
        CreateLocalProjectCommand?.RaiseCanExecuteChanged(); LoadLocalProjectCommand?.RaiseCanExecuteChanged(); SaveLocalProjectCommand?.RaiseCanExecuteChanged(); BackupLocalProjectCommand?.RaiseCanExecuteChanged(); RestoreLocalProjectCommand?.RaiseCanExecuteChanged();
        LoadPlanEditorCommand.RaiseCanExecuteChanged(); ApplyPlanEditsCommand.RaiseCanExecuteChanged(); RejectPlanCommand.RaiseCanExecuteChanged();
        PausePlanCommand.RaiseCanExecuteChanged(); ResumePlanCommand.RaiseCanExecuteChanged();
        LoadRingSizeTableCommand.RaiseCanExecuteChanged(); ApplyRingSizeLabelCommand.RaiseCanExecuteChanged();
        ReviewExecutionHistoryCommand.RaiseCanExecuteChanged(); ExportExecutionHistoryCommand.RaiseCanExecuteChanged(); LoadConversationHistoryCommand.RaiseCanExecuteChanged();
    }
    private void LoadPlanEditor()
    {
        var plan = CurrentPlan ?? throw new InvalidOperationException("No plan.");
        PlanEditorJson = JsonSerializer.Serialize(new { steps = plan.Steps.Select(s =>
        {
            var row = new Dictionary<string, object> { ["stepId"] = s.StepId, ["kind"] = s.Operation.Kind.ToString(), ["x"] = s.Operation.X, ["y"] = s.Operation.Y, ["z"] = s.Operation.Z, ["dependsOn"] = s.DependsOn };
            if (s.Operation.Kind == GeometryOperationKind.CreateSphere) row["radius"] = s.Operation.Radius;
            return row;
        }).ToArray() }, new JsonSerializerOptions { WriteIndented = true });
        _planEditorDirty = false;
        ApprovalConfirmed = false;
        ExecuteApprovedCommand.RaiseCanExecuteChanged();
    }
    private async Task ApplyPlanEditsAsync(CancellationToken token)
    {
        var original = CurrentPlan ?? throw new InvalidOperationException("No plan.");
        ApprovalConfirmed = false;
        var replacement = AiPlanJson.Parse(PlanEditorJson);
        if (!await PlanContextIsCurrentAsync(original, token).ConfigureAwait(true)) return;
        var plan = await _plans.CreateAsync(original.DocumentId, original.DocumentRevision, original.CreatedBy, replacement, token, original.Authoring?.ForUserEdit(original.PlanId)).ConfigureAwait(true);
        if (!await PlanContextIsCurrentAsync(original, token).ConfigureAwait(true)) return;
        CurrentPlan = plan; _planExecutionAttempted = false; PlanPreview = BuildPlanPreview(plan);
        Status = "Edited/reordered typed plan adopted with a NEW identity; review and fresh confirmation required. No operations executed.";
    }
}
