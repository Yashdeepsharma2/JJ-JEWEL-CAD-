using System.IO;
using System.Text.Json;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Presentation;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
    private ExecutionHistoryReview? _reviewedExecutionHistory;
    private string _executionHistorySummary = "No execution history loaded. Review is read-only; local records cannot authorize retry, restore or geometry changes.";
    public string ExecutionHistorySummary { get => _executionHistorySummary; private set => SetProperty(ref _executionHistorySummary, value); }
    public AsyncRelayCommand ReviewExecutionHistoryCommand { get; private set; } = null!;
    public AsyncRelayCommand ExportExecutionHistoryCommand { get; private set; } = null!;
    public AsyncRelayCommand LoadConversationHistoryCommand { get; private set; } = null!;

    private void InitializeHistory()
    {
        ReviewExecutionHistoryCommand = new AsyncRelayCommand(ReviewExecutionHistoryAsync, () => IsPlanningInputEnabled);
        ExportExecutionHistoryCommand = new AsyncRelayCommand(ExportExecutionHistoryAsync, () => IsPlanningInputEnabled && _reviewedExecutionHistory is not null);
        LoadConversationHistoryCommand = new AsyncRelayCommand(LoadConversationHistoryAsync, () => IsPlanningInputEnabled);
        ReviewExecutionHistoryCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Execution history unreadable/truncated/unsupported. Reconcile manually with the host; never retry a consumed attempt.");
        ExportExecutionHistoryCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Minimized history export failed. Choose a new writable filename; existing files are not overwritten.");
        LoadConversationHistoryCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Conversation history load refused. No history or authorization was restored from malformed/oversized content.");
    }
    private async Task ReviewExecutionHistoryAsync(CancellationToken token)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), _configuration.ApplicationName, "execution-history");
        var picker = new OpenFileDialog { Title = "Read retained execution attempt (NOT restore or retry)", Filter = "Execution journal (*.jsonl)|*.jsonl", CheckFileExists = true };
        if (Directory.Exists(folder)) picker.InitialDirectory = folder;
        if (picker.ShowDialog() != true) return;
        _reviewedExecutionHistory = null;
        ExportExecutionHistoryCommand.RaiseCanExecuteChanged();
        ExecutionHistorySummary = "Review in progress. Prior report cleared; journal is not execution authority.";
        var bytes = await ReadLocalAssetAsync(picker.FileName, 2 * 1024 * 1024 + 16384, token).ConfigureAwait(true);
        var report = await Task.Run(() => { using var stream = new MemoryStream(bytes, false); return ExecutionJournalReview.Read(stream); }, token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested();
        _reviewedExecutionHistory = report;
        ExecutionHistorySummary = $"Plan {report.PlanId}; {report.EventCount} recorded events; last recorded state {report.RecordedState?.ToString() ?? "none"}; acknowledgements {report.CompletedSteps}/{report.TotalSteps}.\nReserved {report.ReservedAt:O}; last event {report.LastObservedAt:O}.\nReconciliation required by recorded state: {report.RequiresReconciliation}. Even recorded success requires actual CAD inspection.\n{report.Notice}";
        ExportExecutionHistoryCommand.RaiseCanExecuteChanged();
    }
    private async Task ExportExecutionHistoryAsync(CancellationToken token)
    {
        var report = _reviewedExecutionHistory ?? throw new InvalidOperationException("Review a journal first.");
        var picker = new SaveFileDialog { Title = "Export minimized execution review (new local file only)", Filter = "JSON (*.json)|*.json", DefaultExt = ".json", AddExtension = true, FileName = "execution-review.json", OverwritePrompt = true };
        if (picker.ShowDialog() != true) return;
        await using var output = new FileStream(picker.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, true);
        await JsonSerializer.SerializeAsync(output, new { schemaVersion = 1, content = "Minimized local attempt review; not a checkpoint or authenticated geometry evidence", review = report }, cancellationToken: token).ConfigureAwait(true);
        await output.FlushAsync(token).ConfigureAwait(true);
        Status = "Minimized execution review saved locally. Document/revision, prompts, raw notices and approval hashes omitted; no upload or restore.";
    }
    private async Task LoadConversationHistoryAsync(CancellationToken token)
    {
        var picker = new OpenFileDialog { Title = "Load exported conversation as untrusted display-only history", Filter = "JSON (*.json)|*.json", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        var bytes = await ReadLocalAssetAsync(picker.FileName, ConversationHistoryFile.MaximumBytes, token).ConfigureAwait(true);
        var history = ConversationHistoryFile.Read(bytes);
        var messages = history.Messages.Select(m => new ConversationMessageViewModel(m.Role, m.Text, m.IsUser, m.CreatedAt, m.ProviderId, m.ModelId)).ToArray();
        token.ThrowIfCancellationRequested();
        if (System.Windows.MessageBox.Show("Replace the displayed conversation with this local export? It is untrusted historical text, not a current plan, provider instruction or approval. Current plan/upload consent will be cleared. Attachments are not restored.", "Review historical conversation", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.Yes) return;
        ConversationMessages.Clear();
        foreach (var message in messages) ConversationMessages.Add(message);
        _omittedDisplayMessages = history.OmittedMessages;
        ApprovalConfirmed = false; HasAiConsent = false; CurrentPlan = null;
        RaisePropertyChanged(nameof(ConversationRetentionNotice));
        Status = "Historical display loaded locally. Attribution is imported, not authenticated. No prompt/context upload, attachment, CAD checkpoint or approval restored.";
    }
}
