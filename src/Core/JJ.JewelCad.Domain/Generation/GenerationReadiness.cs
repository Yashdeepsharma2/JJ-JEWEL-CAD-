namespace JJ.JewelCad.Domain.Generation;

public sealed record GenerationModelReview(string Id, string Repository, string Commit, string CodeLicence,
    string LicencePath, string WeightReview, string TestedSystem, int? ReportedVramMiB, string ReportedPrerequisites,
    string NativeOutput, string Limitation);

/// <summary>Pinned source facts, NOT installed models, weight redistribution rights or working integrations.</summary>
public static class GenerationModelReviews
{
    public static IReadOnlyList<GenerationModelReview> All { get; } = Array.AsReadOnly(new[] {
        new GenerationModelReview("trellis-original", "microsoft/TRELLIS", "193e0502b5cb3eb5997ec457d5340e95d09b158e", "MIT", "LICENSE",
            "Exact weight revision/model card and dependencies must be reviewed separately; this pin is original TRELLIS, not every later TRELLIS family.",
            "Linux", 16384, "Python >=3.8; NVIDIA; upstream tested CUDA 11.8/12.2 and A100/A6000. Windows not fully tested.", "GLB/Gaussians/radiance fields",
            "No Gaussian/radiance-field-to-CAD conversion. GLB normalization/inference/Windows runtime unqualified."),
        new GenerationModelReview("hunyuan3d-2", "Tencent-Hunyuan/Hunyuan3D-2", "f8db63096c8282cb27354314d896feba5ba6ff8a", "Tencent Hunyuan 3D 2.0 Community", "LICENSE",
            "Territory exclusions include EU, UK, South Korea; additional commercial terms above 1 million MAU at release. Review full agreement/AUP and exact weights; do not infer jurisdiction/eligibility.",
            "Linux/Windows/macOS (upstream claim)", 6144, "Upstream reports 6 GB shape, 16 GB shape+texture; native renderer builds and torch/CUDA prerequisites apply.", "GLB/mesh",
            "No installed runtime or unreviewed public /send API exposure. Texture/GLB conversion, legal qualification and benchmarks pending."),
        new GenerationModelReview("stable-fast-3d", "Stability-AI/stable-fast-3d", "ff21fc491b4dc5314bf6734c7c0dabd86b5f5bb2", "Stability AI Community (2024-07-05)", "LICENSE.md",
            "Commercial registration/revenue terms apply; USD 1 million threshold and enterprise conditions require exact legal review. Not a blanket permissive licence.",
            "Linux; Windows/MPS experimental", 6144, "Python >=3.8; PyTorch/platform build dependencies; Windows Visual Studio 2022 and matching CUDA/PyTorch. MPS memory differs.", "GLB",
            "No unqualified Windows/MPS performance parity, weight eligibility, automatic texture bake/remesh or GLB-to-CAD import."),
        new GenerationModelReview("triposr", "VAST-AI-Research/TripoSR", "107cefdc244c39106fa830359024f6a2f1c78871", "MIT", "LICENSE",
            "README explicitly includes code/pretrained models/demo under MIT; retain notices and verify exact downloaded artifacts/dependencies separately.",
            "Platform-specific PyTorch/CUDA build", 6144, "Python >=3.8; matching PyTorch/CUDA major and torchmcubes build. Upstream 6 GB default is not measured on this machine.", "OBJ/GLB, usually vertex-coloured",
            "Background removal can download another model. No automatic install/weight load/CPU fallback; coloured OBJ needs explicit appearance-discard review."),
        new GenerationModelReview("instantmesh", "TencentARC/InstantMesh", "08822c52fdc399b93ea00e4fa9e596344ed52ccc", "Apache-2.0", "LICENSE",
            "Repository code licence does not independently clear all weights, Zero123++/base-model dependencies or redistribution/hosted rights.",
            "CUDA environment (exact OS unqualified)", null, "Upstream recommends Python >=3.10, PyTorch >=2.1.0, CUDA >=12.1. One/two GPU demo modes are not a verified VRAM minimum.", "Vertex-coloured OBJ; optional textures",
            "No guessed VRAM requirement, current maintenance guarantee or jewellery geometry benchmark. Additional-model acceptance remains unqualified.")
    });
    public static GenerationModelReview Get(string id) => All.SingleOrDefault(m => m.Id == id)
        ?? throw new DomainValidationException("Unreviewed generation family/version; no automatic substitution.");
}

public sealed record GenerationEnvironmentEvidence(string System, string? PythonVersion, bool? NvidiaAvailable,
    int? ObservedFreeVramMiB, string? TorchVersion, string? CudaVersion, DateTimeOffset ObservedAt);
public sealed record GenerationOperatorReview(string ModelId, string SourceCommit, string WeightManifestSha256,
    bool ExactWeightsAndDependenciesReviewed, bool CommercialAndTerritoryReviewed, bool BackgroundAndScaleReviewed,
    string ReviewReference, DateTimeOffset ReviewedAt);
public sealed record GenerationPreflight(bool MayBenchmark, IReadOnlyList<string> Blockers, string Notice);
public static class GenerationReadiness
{
    public static GenerationPreflight Review(string modelId, GenerationEnvironmentEvidence environment,
        GenerationOperatorReview? approval, DateTimeOffset now)
    {
        var model = GenerationModelReviews.Get(modelId); var blockers = new List<string>();
        if (environment is null) throw new ArgumentNullException(nameof(environment));
        if (environment.ObservedAt > now || now - environment.ObservedAt > TimeSpan.FromHours(24)) blockers.Add("Environment observation stale/invalid.");
        if (model.Id == "trellis-original" && environment.System != "Linux") blockers.Add("Original TRELLIS Windows/runtime path not qualified; use reviewed Linux environment for opt-in benchmarking.");
        if (environment.PythonVersion is null || environment.TorchVersion is null || environment.CudaVersion is null || environment.NvidiaAvailable != true)
            blockers.Add("Python/PyTorch/CUDA/NVIDIA evidence is unknown or absent; package presence is not runtime compatibility proof.");
        if (model.ReportedVramMiB is null) blockers.Add("No sourced VRAM minimum for this exact configuration; operator qualification required.");
        else if (!environment.ObservedFreeVramMiB.HasValue || environment.ObservedFreeVramMiB < model.ReportedVramMiB)
            blockers.Add("Free VRAM below upstream reported baseline or unknown; no CPU/paid fallback.");
        if (approval is null || approval.ModelId != model.Id || approval.SourceCommit != model.Commit ||
            approval.WeightManifestSha256 is null || approval.WeightManifestSha256.Length != 64 || !approval.WeightManifestSha256.All(Uri.IsHexDigit) ||
            !approval.ExactWeightsAndDependenciesReviewed || !approval.CommercialAndTerritoryReviewed || !approval.BackgroundAndScaleReviewed ||
            string.IsNullOrWhiteSpace(approval.ReviewReference) || approval.ReviewReference.Length > 2000 ||
            approval.ReviewedAt > now || now - approval.ReviewedAt > TimeSpan.FromDays(30))
            blockers.Add("Missing/stale exact commit, weights-manifest, dependency, territory/commercial, input/background/scale review.");
        return new(blockers.Count == 0, Array.AsReadOnly(blockers.ToArray()),
            "Preflight only, not installation, compatible runtime execution, model licence certification, visual quality, jewellery dimensions or manufacturing acceptance. No process/network/model was started.");
    }
}
