using System.Globalization;
using System.IO;
using System.Text;
using JJ.JewelCad.Domain.Briefs;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Presentation;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
    private BriefProduct _briefProduct;
    private string _briefMetal = string.Empty, _briefSize = string.Empty, _briefStones = string.Empty, _briefSetting = string.Empty, _briefFreeText = string.Empty;
    private string _briefReview = "Compose a brief locally. No product dimensions or material values are prefilled.";
    private bool _briefReviewed;
    private bool _briefReviewReady;
    public IReadOnlyList<BriefProduct> BriefProducts { get; } = Array.AsReadOnly(Enum.GetValues<BriefProduct>());
    public BriefProduct BriefProduct { get => _briefProduct; set { if (SetProperty(ref _briefProduct, value)) InvalidateBrief(); } }
    public string BriefMetal { get => _briefMetal; set { if (SetProperty(ref _briefMetal, value)) InvalidateBrief(); } }
    public string BriefSize { get => _briefSize; set { if (SetProperty(ref _briefSize, value)) InvalidateBrief(); } }
    public string BriefStones { get => _briefStones; set { if (SetProperty(ref _briefStones, value)) InvalidateBrief(); } }
    public string BriefSetting { get => _briefSetting; set { if (SetProperty(ref _briefSetting, value)) InvalidateBrief(); } }
    public string BriefFreeText { get => _briefFreeText; set { if (SetProperty(ref _briefFreeText, value)) InvalidateBrief(); } }
    public bool BriefReviewed { get => _briefReviewed; set { if (value && !_briefReviewReady) return; if (SetProperty(ref _briefReviewed, value)) UseBriefCommand.RaiseCanExecuteChanged(); } }
    public string BriefReview { get => _briefReview; private set => SetProperty(ref _briefReview, value); }
    public RelayCommand ReviewBriefCommand { get; private set; } = null!;
    public RelayCommand UseBriefCommand { get; private set; } = null!;
    public RelayCommand SaveBriefCommand { get; private set; } = null!;
    public RelayCommand LoadBriefCommand { get; private set; } = null!;
    public System.Collections.ObjectModel.ObservableCollection<ReferenceRequirementViewModel> ReferenceFindings { get; } = new();
    public RelayCommand CopyReviewedFindingsCommand { get; private set; } = null!;
    public AsyncRelayCommand ReviewPackageCommand { get; private set; } = null!;
    public AsyncRelayCommand ExtractPackageCommand { get; private set; } = null!;
    public AsyncRelayCommand CleanupExpiredPackagesCommand { get; private set; } = null!;
    public RelayCommand ClearPackageCommand { get; private set; } = null!;
    private byte[]? _packageSnapshot;
    private ReferencePackageReview? _packageReview;
    private ReferencePackageLease? _packageLease;
    private bool _packageExtractionApproved;
    private string _packageSummary = "No ZIP selected. Review is local and does not analyze or upload archive entries.";
    public bool PackageExtractionApproved { get => _packageExtractionApproved; set { if (SetProperty(ref _packageExtractionApproved, value)) ExtractPackageCommand.RaiseCanExecuteChanged(); } }
    public string PackageSummary { get => _packageSummary; private set => SetProperty(ref _packageSummary, value); }
    private void InitializeBriefs()
    {
        CopyReviewedFindingsCommand = new RelayCommand(CopyReviewedFindings, () => IsPlanningInputEnabled);
        ReviewBriefCommand = new RelayCommand(ReviewStructuredBrief, () => IsPlanningInputEnabled);
        UseBriefCommand = new RelayCommand(() => { Prompt = CurrentBrief().ComposeForReview(); Status = "Reviewed brief copied to editor. Review final prompt/attachments and consent separately before upload. No geometry authorization."; }, () => IsPlanningInputEnabled && BriefReviewed && _briefReviewReady);
        SaveBriefCommand = new RelayCommand(SaveStructuredBrief, () => IsPlanningInputEnabled);
        LoadBriefCommand = new RelayCommand(LoadStructuredBrief, () => IsPlanningInputEnabled);
        ReviewPackageCommand = new AsyncRelayCommand(ReviewPackageAsync, () => IsPlanningInputEnabled);
        ExtractPackageCommand = new AsyncRelayCommand(ExtractPackageAsync, () => IsPlanningInputEnabled && PackageExtractionApproved && _packageSnapshot is not null && _packageReview is not null);
        CleanupExpiredPackagesCommand = new AsyncRelayCommand(CleanupExpiredPackagesAsync, () => IsPlanningInputEnabled);
        CleanupExpiredPackagesCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Expired package cleanup failed/refused. No unmarked legacy/source folder is eligible; retained files need manual inspection.");
        ClearPackageCommand = new RelayCommand(DisposePackageSession, () => IsPlanningInputEnabled);
        ReviewPackageCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "ZIP review failed/refused. No files extracted/uploaded; check paths, size/count/ratio and unsupported archive features.");
        ExtractPackageCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "ZIP extraction failed/refused or canceled. No automatic analysis/upload or source overwrite. Temporary cleanup may require attention if storage is unavailable.");
    }
    private void CopyReviewedFindings()
    {
        try
        {
            var ids = ImageReferences.Select(i => i.Reference.Id).ToArray();
            var selected = ReferenceFindings.Where(f => f.UserReviewed).Select(f => f.Snapshot(ids)).ToArray();
            if (selected.Length == 0) { Status = "Select reviewed findings first; no estimates were automatically accepted."; return; }
            var notes = string.Join("\n", selected.Select(f => FormattableString.Invariant($"[{f.Kind}; image={f.ReferenceId ?? "unlinked"}; provider confidence={(f.ReportedConfidence.HasValue ? f.ReportedConfidence.Value.ToString("R", CultureInfo.InvariantCulture) + " (uncalibrated)" : "unknown")}; normalized region={(f.Region is null ? "unknown" : $"{f.Region.X:R},{f.Region.Y:R},{f.Region.Width:R},{f.Region.Height:R}")}; user-reviewed, NOT independently verified] {f.Text}")));
            if (BriefFreeText.Length + notes.Length + 1 > 8000) throw new InvalidDataException("Reviewed findings exceed brief text budget.");
            BriefFreeText += "\n" + notes;
            Status = "Reviewed reference statements copied as labelled unverified brief notes. Review missing dimensions/conflicts and explicitly use the brief; no upload or CAD mutation.";
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or IOException) { ReportFailure(e, "Findings refused. Use only supplied image IDs and bounded reviewed notes; no evidence or confidence was invented."); }
    }
    private StructuredDesignBrief CurrentBrief() => new(1, BriefProduct, BriefMetal, BriefSize, BriefStones, BriefSetting, BriefFreeText);
    private void InvalidateBrief()
    {
        _briefReviewReady = false; BriefReviewed = false;
        BriefReview = "Brief changed—review missing fields, explicit measurements and conflicts again before using it.";
    }
    private void ReviewStructuredBrief()
    {
        _briefReviewReady = false; BriefReviewed = false;
        try
        {
            var brief = CurrentBrief(); var text = brief.ComposeForReview();
            var review = BriefMeasurementReader.Review(string.Join("\n", BriefSize, BriefStones, BriefSetting, BriefFreeText), "structured brief fields");
            var builder = new StringBuilder(text).AppendLine("\nExplicit length candidates (not verified measurements):");
            foreach (var row in review.Measurements) builder.AppendLine(FormattableString.Invariant($"{row.Label}: {row.Original} => {row.Millimeters} mm; written decimal places {row.WrittenDecimalPlaces}; source {row.Source}, offset {row.Start}"));
            foreach (var warning in review.Warnings) builder.AppendLine("REVIEW: " + warning);
            BriefReview = builder.AppendLine(review.Notice).ToString(); _briefReviewReady = !review.HasConflicts; BriefReviewed = false;
        }
        catch (Exception e) when (e is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException) { ReportFailure(e, "Brief review refused. Use bounded fields and explicit labelled decimal lengths with units; no values were corrected automatically."); }
    }
    private void SaveStructuredBrief()
    {
        try
        {
            var brief = CurrentBrief(); brief.Validate();
            var picker = new SaveFileDialog { Title = "Save reusable private design brief (new file only)", Filter = "Design brief JSON (*.json)|*.json", DefaultExt = ".json", AddExtension = true, FileName = "design-brief.json", OverwritePrompt = true };
            if (picker.ShowDialog() == true) { DesignBriefFile.SaveNew(picker.FileName, brief); Status = "Brief saved locally. Existing files are not overwritten; approval/credentials are not saved."; }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or UnauthorizedAccessException) { ReportFailure(e, "Brief save refused/failed. Choose a new writable filename; no existing file is overwritten."); }
    }
    private void LoadStructuredBrief()
    {
        try
        {
            var picker = new OpenFileDialog { Title = "Load private brief (review required, never restores approval)", Filter = "Design brief JSON (*.json)|*.json", CheckFileExists = true };
            if (picker.ShowDialog() != true) return;
            var brief = DesignBriefFile.Load(picker.FileName);
            BriefProduct = brief.Product; BriefMetal = brief.Metal; BriefSize = brief.Size; BriefStones = brief.Stones; BriefSetting = brief.Setting; BriefFreeText = brief.FreeText;
            InvalidateBrief(); ReviewStructuredBrief();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or UnauthorizedAccessException or System.Text.Json.JsonException) { ReportFailure(e, "Brief load refused/failed. Unsupported/malformed brief; no prompt or approval restored."); }
    }
    private async Task ReviewPackageAsync(CancellationToken token)
    {
        var picker = new OpenFileDialog { Title = "Review ZIP reference package locally", Filter = "ZIP (*.zip)|*.zip", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        var bytes = await ReadLocalAssetAsync(picker.FileName, ReferencePackageReader.MaximumArchiveBytes, token).ConfigureAwait(true);
        var review = await Task.Run(() => ReferencePackageReader.Review(bytes), token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested();
        ClearPackage(); _packageSnapshot = bytes; _packageReview = review; PackageExtractionApproved = false;
        PackageSummary = "ZIP SHA-256: " + review.SourceSha256 + "\nDeclared expanded bytes: " + review.ExpandedBytes.ToString(CultureInfo.InvariantCulture) + "\n" +
            string.Join("\n", review.Entries.Select(e => $"{e.RelativePath} · {e.Bytes:N0} bytes · {e.Kind} · supported subset: {e.Supported}")) + "\n" + review.Notice;
    }
    private async Task ExtractPackageAsync(CancellationToken token)
    {
        if (!PackageExtractionApproved || _packageSnapshot is null || _packageReview is null) throw new InvalidOperationException("Review and approve exact package first.");
        if (_packageLease is not null) throw new InvalidOperationException("Clear current extraction before extracting again.");
        var lease = await ReferencePackageReader.ExtractAsync(_packageSnapshot, _packageReview.SourceSha256, true, token).ConfigureAwait(true);
        if (token.IsCancellationRequested) { lease.Dispose(); token.ThrowIfCancellationRequested(); }
        _packageLease = lease;
        PackageExtractionApproved = false;
        PackageSummary += "\nEXTRACTED to owned temporary directory: " + _packageLease.Root + "\n" + string.Join("\n", _packageLease.Files.Select(f => f.RelativePath + " · SHA-256 " + f.Sha256)) +
            "\nNo entry opened, analyzed, imported or uploaded. Clear/New/close removes this extraction; Use Clean expired packages to remove inactive marked extractions after 24 hours; unmarked legacy folders require manual review. Temporary data is not encrypted or an OS sandbox.";
    }
    private async Task CleanupExpiredPackagesAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = await Task.Run(() => ReferencePackageRetention.CleanupExpired(Path.GetTempPath(), DateTimeOffset.UtcNow, TimeSpan.FromHours(24)), token).ConfigureAwait(true);
        PackageSummary = $"Expired package cleanup: {result.Removed} removed; {result.RetainedOrUnavailable} retained/unavailable; scan limited: {result.ScanLimited}. Only marked inactive folders older than 24 hours qualify. Source files and active leases are preserved; not secure erase.";
    }
    private void ClearPackage()
    {
        _packageLease?.Dispose(); _packageLease = null; _packageSnapshot = null; _packageReview = null;
        PackageExtractionApproved = false; PackageSummary = "Package cleared locally. Original ZIP unchanged; deletion is not certified secure erase.";
    }
    public void DisposePackageSession()
    {
        ReviewPackageCommand.Cancel(); ExtractPackageCommand.Cancel();
        try { ClearPackage(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ReportFailure(e, "Temporary package cleanup failed. Owned temporary files may remain; remove them locally when accessible."); }
    }
}
