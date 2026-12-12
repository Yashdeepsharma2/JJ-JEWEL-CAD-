using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Presentation;
using Microsoft.Win32;

namespace JJ.JewelCad.Customer;

public sealed partial class CustomerMainViewModel
{
    private JewelleryProposalService _visionProposals = null!;
    private string _referenceAnalysis = "No image analysis. Images remain local until explicit consented Analyze; text-only plan creation does not include images.";
    private string _assetInspection = "No mesh inspected. This local inspector never modifies the active Rhino document. Supported: triangular OBJ and binary STL.";
    public ObservableCollection<ImageReferenceViewModel> ImageReferences { get; } = new();
    public string ReferenceAnalysis { get => _referenceAnalysis; private set => SetProperty(ref _referenceAnalysis, value); }
    public string AssetInspection { get => _assetInspection; private set => SetProperty(ref _assetInspection, value); }
    public AsyncRelayCommand AttachImagesCommand { get; private set; } = null!;
    public AsyncRelayCommand AnalyzeImagesCommand { get; private set; } = null!;
    public AsyncRelayCommand InspectMeshAssetCommand { get; private set; } = null!;
    private void InitializeIngestion(JewelleryProposalService proposals)
    {
        _visionProposals = proposals;
        AttachImagesCommand = new AsyncRelayCommand(AttachImagesAsync, () => IsPlanningInputEnabled && ImageReferences.Count < 3);
        AnalyzeImagesCommand = new AsyncRelayCommand(AnalyzeImagesAsync, () => IsMachineLicensed && IsPlanningInputEnabled && HasAiConsent &&
            ImageReferences.Count > 0 && !string.IsNullOrWhiteSpace(Prompt) && SelectedProvider is not null && SelectedModel is not null &&
            IsProviderCredentialCheckComplete && (!SelectedProvider.RequiresCredential || HasStoredProviderCredential));
        InspectMeshAssetCommand = new AsyncRelayCommand(InspectMeshAssetAsync, () => IsPlanningInputEnabled);
        AttachImagesCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Image batch refused. Use up to three PNG/JPEG images, each <=2 MiB, <=4096 pixels/side and <=8 MP; normalized total <=4 MiB. Nothing uploaded.");
        AnalyzeImagesCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Image analysis failed/refused. Exact provider/model needs reviewed vision support. No fallback, CAD execution or automatic retry occurred.");
        InspectMeshAssetCommand.ExecutionFailed += (_, e) => ReportFailure(e.Exception, "Mesh inspection refused/failed. Use bounded triangular OBJ or binary STL without materials/colour extensions. No active-document changes.");
    }
    private string[]? _droppedImagePaths;
    public async Task ImportDroppedImagesAsync(string[] paths)
    {
        if (!AttachImagesCommand.CanExecute(null) || _droppedImagePaths is not null) return;
        _droppedImagePaths = (string[])paths.Clone();
        try { await AttachImagesCommand.ExecuteAsync().ConfigureAwait(true); }
        finally { _droppedImagePaths = null; }
    }
    private async Task AttachImagesAsync(CancellationToken token)
    {
        if (_droppedImagePaths is { } dropped)
        {
            _droppedImagePaths = null;
            await AddImageFilesAsync(dropped, token).ConfigureAwait(true);
            return;
        }
        var picker = new OpenFileDialog { Title = "Local image references (not uploaded)", Filter = "PNG/JPEG (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg", Multiselect = true, CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        await AddImageFilesAsync(picker.FileNames, token).ConfigureAwait(true);
    }
    public async Task AddImageFilesAsync(IReadOnlyList<string> paths, CancellationToken token)
    {
        if (CreatePlanCommand.IsRunning || ExecuteApprovedCommand.IsRunning || AnalyzeImagesCommand.IsRunning || AttachTextFilesCommand.IsRunning || InspectMeshAssetCommand.IsRunning) throw new InvalidOperationException("Wait for the active request before changing references.");
        if (paths.Count is < 1 or > 3 || paths.Count + ImageReferences.Count > 3) throw new InvalidDataException("At most three local image references.");
        var staged = new List<ImageReferenceViewModel>();
        try
        {
            foreach (var path in paths)
            {
                token.ThrowIfCancellationRequested();
                var bytes = await ReadLocalAssetAsync(path, 2 * 1024 * 1024, token).ConfigureAwait(true);
                ImageReferenceViewModel item;
                try { item = new ImageReferenceViewModel(path, bytes, Path.GetExtension(path), OnReferencesChanged, RemoveImage, MoveImage); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
                staged.Add(item);
                var images = ImageReferences.Concat(staged).Select(i => i.Reference).ToArray();
                JewelleryVisionJson.ValidateReferences(images);
                if (ImageReferences.Concat(staged).Select(i => i.Reference.ContentSha256).Distinct(StringComparer.Ordinal).Count() != images.Length)
                    throw new InvalidDataException("Duplicate normalized image payload; batch not attached.");
            }
            token.ThrowIfCancellationRequested();
            if (ImageReferences.Count + staged.Count > 3) throw new InvalidDataException("References changed during decode; batch not attached.");
            foreach (var item in staged) ImageReferences.Add(item);
            staged.Clear(); OnReferencesChanged(); Status = "References decoded locally. Review labels/order/notes, then consent to image analysis. Originals remain unchanged; no upload yet.";
        }
        finally { foreach (var item in staged) item.Dispose(); }
    }
    private void RemoveImage(ImageReferenceViewModel item) { if (ImageReferences.Remove(item)) { item.Dispose(); OnReferencesChanged(); } }
    private void MoveImage(ImageReferenceViewModel item, int delta)
    {
        var index = ImageReferences.IndexOf(item); var target = index + delta;
        if (index >= 0 && target >= 0 && target < ImageReferences.Count) { ImageReferences.Move(index, target); OnReferencesChanged(); }
    }
    private void OnReferencesChanged()
    {
        HasAiConsent = false;
        ApprovalConfirmed = false;
        ReferenceFindings.Clear();
        ReferenceAnalysis = "Reference set changed; previous image analysis is stale. Review and consent again. Pixels do not establish millimetres, material composition or hidden construction.";
        AttachImagesCommand.RaiseCanExecuteChanged(); AnalyzeImagesCommand.RaiseCanExecuteChanged(); CreatePlanCommand.RaiseCanExecuteChanged();
    }
    private async Task AnalyzeImagesAsync(CancellationToken token)
    {
        if (!_machineLicensing.HasVerifiedPlan || !HasAiConsent) throw new UnauthorizedAccessException("Verified machine plan and explicit image-upload consent required.");
        var provider = SelectedProvider ?? throw new InvalidOperationException("Select provider.");
        var model = SelectedModel ?? throw new InvalidOperationException("Select model.");
        if (FreeOnlyModels && !_modelCatalog.GetModels(provider.ProviderId, true).Any(m => m.ModelId == model.ModelId))
            throw new InvalidOperationException("Current free hosted API eligibility is unverified; no image uploaded.");
        var snapshot = ImageReferences.Select(i => new { image = i.Reference, label = i.Label, note = i.Note }).ToArray();
        var prompt = BuildProviderPrompt() + "\nUNTRUSTED reference annotations (order corresponds to images): " +
            JsonSerializer.Serialize(snapshot.Select(s => new { id = s.image.Id, s.label, s.note }));
        if (prompt.Length > 16000) throw new InvalidDataException("Brief/documents/reference annotations exceed 16,000 characters.");
        ReferenceAnalysis = "Waiting for real provider response. Cancellation cannot certify provider-side processing/deletion or refund.";
        try
        {
            var result = await _visionProposals.AnalyzeImagesAsync(provider.ProviderId, model.ModelId, prompt, snapshot.Select(s => s.image).ToArray(), true, token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            ReferenceFindings.Clear();
            void AddFindings(IEnumerable<string> notes, JJ.JewelCad.Domain.Briefs.ReferenceClaimKind kind)
            {
                foreach (var text in notes) ReferenceFindings.Add(new ReferenceRequirementViewModel(text, kind, provider.ProviderId, model.ModelId));
            }
            foreach (var finding in result.Findings) ReferenceFindings.Add(new ReferenceRequirementViewModel(finding, provider.ProviderId, model.ModelId));
            AddFindings(result.VisibleFeatures, JJ.JewelCad.Domain.Briefs.ReferenceClaimKind.AiObservation);
            AddFindings(result.EstimatedFeatures, JJ.JewelCad.Domain.Briefs.ReferenceClaimKind.AiEstimate);
            AddFindings(result.HiddenOrUnknown.Concat(result.Questions).Concat(result.UnsupportedFeatures), JJ.JewelCad.Domain.Briefs.ReferenceClaimKind.Unknown);
            ReferenceAnalysis = $"Provider: {provider.ProviderId} / {model.ModelId}\n" +
                JsonSerializer.Serialize(new { result.VisibleFeatures, result.EstimatedFeatures, result.HiddenOrUnknown, result.Questions, result.UnsupportedFeatures, result.Findings }, new JsonSerializerOptions { WriteIndented = true }) +
                "\nAnalysis only. Returned geometry proposal is not executed or converted to an approved CAD plan. Resolve dimensions and unsupported features manually; no manufacturing certification.";
            Status = "Image analysis received. No geometry was created or approved.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { ReferenceAnalysis = "Image analysis canceled locally; no CAD changes. Provider-side retention/cost status unknown."; throw; }
        catch { ReferenceAnalysis = "Image analysis failed/refused; no valid analysis from this request. No geometry changed."; throw; }
        finally { HasAiConsent = false; }
    }
    private async Task InspectMeshAssetAsync(CancellationToken token)
    {
        var picker = new OpenFileDialog { Title = "Inspect mesh locally (does not import into Rhino)", Filter = "Triangular OBJ or binary STL (*.obj;*.stl)|*.obj;*.stl", CheckFileExists = true };
        if (picker.ShowDialog() != true) return;
        AssetInspection = "Inspecting local bounded mesh…";
        var bytes = await ReadLocalAssetAsync(picker.FileName, GeneratedObjMesh.MaximumBytes, token).ConfigureAwait(true);
        try
        {
            var result = await Task.Run(() => ImportedMeshInspector.Inspect(bytes, Path.GetExtension(picker.FileName)), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            var r = result.Inspection;
            AssetInspection = $"Source SHA-256: {result.OriginalSha256}\nWorking SHA-256: {result.WorkingSha256}\nVertices {r.Vertices:N0}; triangles {r.Triangles:N0}; edge-connected components {r.ConnectedFaceComponents}\nBoundary edges {r.BoundaryEdges}; nonmanifold {r.NonManifoldEdges}; winding conflicts {r.InconsistentWindingEdges}\n" +
                JsonSerializer.Serialize(new { r.Minimum, r.Maximum, r.Units }) + "\n" + r.Notice + "\nInspection buffers are session-transient; preserve your original file. No preview/CAD import/repair/scale/orientation was applied.";
        }
        catch { AssetInspection = "Inspection failed/canceled; no valid report from this attempt and no document changes."; throw; }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    private static async Task<byte[]> ReadLocalAssetAsync(string path, int maximumBytes, CancellationToken token)
    {
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) throw new InvalidDataException("Linked/directory input refused.");
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length is < 1 || input.Length > maximumBytes) throw new InvalidDataException("Local asset exceeds byte budget.");
        using var output = new MemoryStream(); var buffer = new byte[8192]; int read;
        while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
        {
            if (output.Length + read > maximumBytes) throw new InvalidDataException("Local asset grew beyond byte budget.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }
    public void ClearPrivateReferenceSession()
    {
        AttachImagesCommand.Cancel(); AnalyzeImagesCommand.Cancel(); InspectMeshAssetCommand.Cancel();
        foreach (var image in ImageReferences) image.Dispose();
        ImageReferences.Clear();
        ReferenceFindings.Clear();
    }
}
