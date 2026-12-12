using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using JJ.JewelCad.AI;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;
using JJ.JewelCad.Domain.Models;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Files;
using JJ.JewelCad.Infrastructure.Http;
using Microsoft.Extensions.Options;

internal static class ModelFrameworkChecks
{
    public static async Task RunAsync()
    {
        GenerationSafetyChecks();
        IngestionWorkspaceChecks.Run();
        await BriefPackageChecks.RunAsync();
        await PlanningExecutionChecks.RunAsync();
        Console.WriteLine("Synthetic model-framework stage: registry/router");
        var now = DateTimeOffset.UtcNow;
        var reviewed = Model("operator", "reviewed", now, ModelCapabilities.Planning | ModelCapabilities.TextTo3D);
        var registry = new AiModelRegistry(); registry.Register(reviewed);
        registry.ObserveCatalogue("operator", new[] { "reviewed", "discovered" }, now);
        if (registry.Search().Count != 2 || registry.Search(query: "discovered")[0].ApprovedForRequests || registry.Search(query: "discovered")[0].Capabilities != ModelCapabilities.Unknown)
            throw new Exception("Discovery granted capabilities/approval.");
        registry.SetFavourite("operator", "reviewed", true); registry.SetDefault(ModelTask.Planning, "operator", "reviewed");
        if (registry.Search(favouritesOnly: true).Count != 1 || registry.GetDefault(ModelTask.Planning)?.ModelId != "reviewed") throw new Exception("Registry preferences lost identity.");
        DomainRefuse(() => registry.ObserveCatalogue("operator", new[] { "reviewed", "reviewed" }, now));
        if (registry.Search().Count != 2) throw new Exception("Malformed discovery partially changed registry.");
        registry.ObserveCatalogue("operator", new[] { "discovered" }, now);
        if (registry.Search(query: "reviewed")[0].Availability != ModelAvailability.Unavailable) throw new Exception("Catalogue removal not reflected.");
        if (!AiModelTaskRouter.Review(reviewed, null, ModelTask.Planning, now, TimeSpan.FromHours(24), true, true, false).Allowed)
            throw new Exception("Qualified explicit primary refused.");
        if (AiModelTaskRouter.Review(reviewed, null, ModelTask.Vision, now, TimeSpan.FromHours(24), true, true, false).Allowed)
            throw new Exception("Router inferred missing vision.");
        var stale = reviewed with { VerifiedAt = now.AddDays(-2) };
        if (AiModelTaskRouter.Review(stale, reviewed, ModelTask.Planning, now, TimeSpan.FromHours(24), true, true, false).Allowed ||
            !AiModelTaskRouter.Review(stale, reviewed, ModelTask.Planning, now, TimeSpan.FromHours(24), true, true, true).IsBackup)
            throw new Exception("Backup routing ignored consent or stale metadata.");
        if (AiModelTaskRouter.Review(reviewed with { Cost = ModelCostStatus.Unknown }, null, ModelTask.Planning, now, TimeSpan.FromHours(24), true, true, false).Allowed)
            throw new Exception("Unknown cost treated as free.");
        DomainRefuse(() => registry.Register(reviewed with { SchemaVersion = 2 }));
        DomainRefuse(() => registry.Register(reviewed with { MetadataSourceUrl = null }));
        Console.WriteLine("Synthetic model-framework stage: endpoint/auth policy");
        var local = Provider("http://127.0.0.1:8080/v1/chat/completions");
        Refuse(() => AiProviderWireProtocol.ValidateEndpoint(local));
        local.AllowLoopbackHttp = true; local.AuthenticationRequired = false;
        using (var request = AiProviderWireProtocol.Create(local, "", "rules", "brief"))
            if (request.Headers.Authorization is not null) throw new Exception("Synthetic local auth invented.");
        local.Endpoint = "http://remote.example/v1/chat/completions"; Refuse(() => AiProviderWireProtocol.ValidateEndpoint(local));
        local.Endpoint = "https://remote.example/v1/chat/completions"; Refuse(() => AiProviderWireProtocol.ValidateEndpoint(local));
        var hf = Provider("https://router.huggingface.co/v1/chat/completions"); hf.WireProtocol = AiProviderWireProtocol.HuggingFace; hf.Model = "namespace/model";
        Refuse(() => AiProviderWireProtocol.ValidateEndpoint(hf)); hf.PinnedProvider = "reviewed-upstream";
        using (var request = AiProviderWireProtocol.Create(hf, "test", "rules", "brief"))
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            if (body.RootElement.GetProperty("model").GetString() != "namespace/model:reviewed-upstream") throw new Exception("HF routed upstream not explicit.");
        }
        hf.Endpoint = "https://deployment.endpoints.huggingface.cloud/v1/chat/completions"; hf.PinnedProvider = "";
        AiProviderWireProtocol.ValidateEndpoint(hf);
        hf.Endpoint = "https://endpoints.huggingface.cloud.attacker.example/v1/chat/completions"; Refuse(() => AiProviderWireProtocol.ValidateEndpoint(hf));
        var generic = Provider("https://compatible.example/v1/chat/completions");
        var secrets = new Secrets(); generic.HeaderSecretReferences["Authorization"] = "reference";
        Refuse(() => AiProviderWireProtocol.ValidateEndpoint(generic)); generic.HeaderSecretReferences.Clear();
        generic.HeaderSecretReferences["X-Deployment-Key"] = "header-reference";
        using (var request = await AiProviderWireProtocol.CreateWithSecretsAsync(generic, secrets, "rules", "brief", CancellationToken.None))
            if (request.Headers.GetValues("X-Deployment-Key").Single() != "fixture-secret" || secrets.Returned.Any(b => b != 0)) throw new Exception("Secure custom header mapping/byte cleanup failed.");
        generic.ReviewedModels.Add(reviewed);
        generic.Id = "operator";
        if (AiProviderModelSelection.Resolve(generic, "reviewed", ModelTask.Planning).Model != "reviewed" || generic.Model == "reviewed") throw new Exception("Reviewed model selection mutated shared configuration.");
        try { AiProviderModelSelection.Resolve(generic, "reviewed", ModelTask.Planning, registry); throw new Exception("Catalogue removal was ignored during actual request model resolution."); }
        catch (InvalidOperationException) { }
        Console.WriteLine("Synthetic model-framework stage: metadata schema");
        await DiscoveryChecks(generic, secrets, registry);
        await HuggingFaceMetadataChecks(secrets);
        Console.WriteLine("Synthetic model-framework stage: real loopback fixture");
        await LoopbackCheck();
        Console.WriteLine("Synthetic model-framework stage: synthetic mesh jobs");
        await GenerationChecks(reviewed);
        Console.WriteLine("PASS: HF/generic/local wire policies, secret-backed headers, real loopback HTTP, bounded discovery/registry/routing and mocked generation/download/normalization; no hosted/live inference or CAD claim.");
    }
    private static async Task DiscoveryChecks(AiProviderEndpointOptions provider, Secrets secrets, AiModelRegistry registry)
    {
        var body = "{\"data\":[{\"id\":\"observed-only\"}]}";
        var calls = 0;
        var factory = new HttpJsonClientFactory(new Factory(request => {
            calls++; if (request.Method != HttpMethod.Get || request.RequestUri?.AbsolutePath != "/v1/models" || request.Content is not null) throw new Exception("Discovery transmitted prompt or guessed route.");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }));
        var discovery = new AiModelDiscoveryService(Options.Create(new AiProviderOptions { Providers = new() { provider } }), secrets, factory, registry);
        try { await discovery.RefreshCompatibleAsync(provider.Id, false, CancellationToken.None); throw new Exception("Metadata sent without consent."); } catch (UnauthorizedAccessException) { }
        if (calls != 0) throw new Exception("Nonconsented discovery connected.");
        if (await discovery.RefreshCompatibleAsync(provider.Id, true, CancellationToken.None) != 1) throw new Exception("Discovery did not parse observed IDs.");
        body = "{\"data\":[{\"id\":\"first\",\"id\":\"last\"}]}";
        try { await discovery.RefreshCompatibleAsync(provider.Id, true, CancellationToken.None); throw new Exception("Ambiguous metadata adopted."); } catch (InvalidDataException) { }
        if (registry.Search(query: "observed-only").Count != 1) throw new Exception("Failed refresh discarded prior catalogue.");
    }
    private static async Task HuggingFaceMetadataChecks(Secrets secrets)
    {
        var provider = Provider("https://router.huggingface.co/v1/chat/completions");
        provider.WireProtocol = AiProviderWireProtocol.HuggingFace; provider.Model = "namespace/model"; provider.PinnedProvider = "reviewed-upstream";
        var status = HttpStatusCode.OK;
        var factory = new HttpJsonClientFactory(new Factory(request => {
            if (request.Headers.Authorization is not null || request.Headers.Any() || request.RequestUri?.Host != "huggingface.co" || request.RequestUri?.AbsolutePath != "/api/models/namespace/model")
                throw new Exception("Hub metadata received inference headers or unexpected URL.");
            return new HttpResponseMessage(status) { Content = new StringContent(status == HttpStatusCode.OK
                ? "{\"id\":\"namespace/model\",\"pipeline_tag\":\"text-generation\",\"gated\":\"manual\",\"cardData\":{\"license\":\"fixture-not-a-commercial-clearance\"}}" : "private-upstream-error") };
        }));
        var discovery = new AiModelDiscoveryService(Options.Create(new AiProviderOptions { Providers = new() { provider } }), secrets, factory, new AiModelRegistry());
        var card = await discovery.ReadHuggingFaceCardAsync(provider.Id, provider.Model, true, CancellationToken.None);
        if (card.Gated != "manual" || card.LicenceTag != "fixture-not-a-commercial-clearance") throw new Exception("Hub gated/licence metadata lost.");
        foreach (var error in new[] { HttpStatusCode.Forbidden, HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests })
        {
            status = error;
            try { await discovery.ReadHuggingFaceCardAsync(provider.Id, provider.Model, true, CancellationToken.None); throw new Exception("Unavailable/gated Hub returned healthy metadata."); }
            catch (HttpApiException failure) { if (failure.StatusCode != (int)error || failure.Message.Contains("private-upstream-error")) throw; }
        }
    }

    private static async Task LoopbackCheck()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var serve = Task.Run(async () => {
                using var client = await listener.AcceptTcpClientAsync(deadline.Token); await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, true); string? line; var length = 0;
                while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync(deadline.Token)))
                { if (line.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase)) throw new Exception("Local no-auth endpoint received key.");
                  if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = int.Parse(line[15..].Trim()); }
                if (length > 10000) throw new Exception("Unexpected local request size.");
                if (length > 0) await reader.ReadBlockAsync(new char[length], 0, length);
                const string json = "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"{}\"}}]}";
                var bytes = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + Encoding.UTF8.GetByteCount(json) + "\r\nConnection: close\r\n\r\n" + json);
                await stream.WriteAsync(bytes, deadline.Token);
            }, deadline.Token);
            var local = Provider("http://127.0.0.1:" + port + "/v1/chat/completions"); local.AllowLoopbackHttp = true; local.AuthenticationRequired = false;
            using var request = AiProviderWireProtocol.Create(local, "", "rules", "brief");
            request.Content!.Headers.ContentLength = (await request.Content.ReadAsByteArrayAsync(deadline.Token)).Length;
            using var http = new HttpJsonClient(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }));
            if (await AiProviderWireProtocol.SendTextAsync(http, request, local, 100, deadline.Token) != "{}") throw new Exception("Real loopback implementation failed.");
            await serve.WaitAsync(deadline.Token);
        }
        finally { listener.Stop(); }
    }
    private static async Task GenerationChecks(AiModelRegistration model)
    {
        const string obj = "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";
        var payload = obj; var interrupted = false; var downloadStatus = HttpStatusCode.OK;
        var factory = new HttpJsonClientFactory(new Factory(request => {
            if (request.Headers.Authorization is not null || request.Headers.Any(h => h.Key.StartsWith("X-"))) throw new Exception("Inference credential leaked to result host.");
            return new HttpResponseMessage(downloadStatus) { Content = interrupted ? new BrokenContent() : new StringContent(payload) };
        }));
        var adapter = new Adapter(model); var coordinator = new MeshGenerationCoordinator(factory);
        var request = new MeshGenerationRequest("Synthetic mesh test; no real design", Array.Empty<JewelleryVisionReference>(), true);
        string path;
        using (var candidate = await coordinator.GenerateAsync(adapter, request, null, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), CancellationToken.None))
        { path = candidate.Path; if (!File.Exists(path) || candidate.Provenance.Units != "unknown" || candidate.Provenance.SourceSha256.Length != 64) throw new Exception("Generation provenance missing or units invented."); }
        if (File.Exists(path)) throw new Exception("Owned temporary candidate not cleaned.");
        payload = "mtllib https://attacker.example/model.mtl\n" + obj;
        try { await coordinator.GenerateAsync(adapter, request, null, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), CancellationToken.None); throw new Exception("External OBJ link accepted."); } catch (InvalidDataException) { }
        if (adapter.CancelCalls != 1) throw new Exception("Failure did not attempt bounded remote cancellation.");
        adapter.Url = new Uri("https://unapproved.example/model.obj"); payload = obj;
        try { await coordinator.GenerateAsync(adapter, request, null, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), CancellationToken.None); throw new Exception("Unapproved result host accepted."); } catch (InvalidDataException) { }
        adapter.Url = new Uri("https://result.example/model.obj"); interrupted = true;
        try { await coordinator.GenerateAsync(adapter, request, null, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), CancellationToken.None); throw new Exception("Interrupted transfer produced a candidate."); }
        catch (InvalidDataException error) { if (error.InnerException is not null || error.Message.Contains("private-download")) throw; }
        interrupted = false; downloadStatus = HttpStatusCode.Redirect;
        try { await coordinator.GenerateAsync(adapter, request, null, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), CancellationToken.None); throw new Exception("Result redirect adopted/followed."); }
        catch (HttpApiException error) { if (error.StatusCode != 302) throw; }
        downloadStatus = HttpStatusCode.OK; adapter.NeverCompletes = true;
        try { await coordinator.GenerateAsync(adapter, request, null, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(10), CancellationToken.None); throw new Exception("Generation timeout not enforced."); } catch (OperationCanceledException) { }
        var before = adapter.SubmitCalls;
        try { await coordinator.GenerateAsync(adapter, request with { UploadConsented = false }, null, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(10), CancellationToken.None); throw new Exception("Generation submitted without upload consent."); } catch (UnauthorizedAccessException) { }
        if (before != adapter.SubmitCalls) throw new Exception("Nonconsented job submitted.");
        foreach (var invalid in new[] { "", "v NaN 0 0\n", obj.Replace("f 1 2 3", "f 1 1 3"), obj.Replace("f 1 2 3", "f 1 2 99"), obj.Replace("f 1 2 3", "f -1 2 3") })
        { try { GeneratedObjMesh.Normalize(Encoding.UTF8.GetBytes(invalid)); throw new Exception("Invalid generated mesh accepted."); } catch (InvalidDataException) { } }
    }
    private static AiModelRegistration Model(string provider, string id, DateTimeOffset now, ModelCapabilities capabilities) =>
        new(1, provider, id, "Synthetic metadata fixture", "fixture-v1", capabilities | ModelCapabilities.Text, null, ModelCostStatus.Free, true,
            "Synthetic test licence (not a real licence)", "https://source.example/licence", "https://source.example/model", now, ModelAvailability.Available, now, true) { FreeAccess = new FreeAccessReview(ModelAccessKind.FreeHosted, "https://source.example/free-api", now, true, "Synthetic quota fixture; not a real provider claim") };
    private static AiProviderEndpointOptions Provider(string endpoint) => new() { Id = "operator", Endpoint = endpoint, Model = "primary", SecretReference = "reference", Enabled = true };
    private static void Refuse(Action action) { try { action(); } catch (ArgumentException) { return; } throw new Exception("Unsafe endpoint/header configuration accepted."); }
    private static void DomainRefuse(Action action) { try { action(); } catch (DomainValidationException) { return; } throw new Exception("Invalid registry mutation accepted."); }
    private sealed class Secrets : ISecretStore
    {
        public byte[] Returned { get; private set; } = Array.Empty<byte>();
        public Task<byte[]?> ReadAsync(string key, CancellationToken token) { Returned = Encoding.UTF8.GetBytes("fixture-secret"); return Task.FromResult<byte[]?>(Returned); }
        public Task SaveAsync(string key, ReadOnlyMemory<byte> secret, CancellationToken token) => throw new NotSupportedException();
        public Task DeleteAsync(string key, CancellationToken token) => throw new NotSupportedException();
    }
    private sealed class Factory(Func<HttpRequestMessage, HttpResponseMessage> respond) : IHttpClientFactory
    { public HttpClient CreateClient(string name) => new(new Handler(respond)); }
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(respond(request)); } }
    private sealed class BrokenContent : HttpContent
    {
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.FromException(new IOException("private-download-signature must not reach diagnostic output"));
    }
    private static void GenerationSafetyChecks()
    {
        var now = DateTimeOffset.UtcNow;
        var env = new JJ.JewelCad.Domain.Generation.GenerationEnvironmentEvidence("Linux", "3.10", true, 24000, "2.1", "12.1", now);
        var model = JJ.JewelCad.Domain.Generation.GenerationModelReviews.Get("triposr");
        var approval = new JJ.JewelCad.Domain.Generation.GenerationOperatorReview(model.Id, model.Commit, new string('a', 64), true, true, true, "synthetic-only", now);
        if (JJ.JewelCad.Domain.Generation.GenerationReadiness.Review(model.Id, env, null, now).MayBenchmark ||
            JJ.JewelCad.Domain.Generation.GenerationReadiness.Review(model.Id, env with { ObservedFreeVramMiB = null }, approval, now).MayBenchmark ||
            JJ.JewelCad.Domain.Generation.GenerationReadiness.Review(model.Id, env, approval with { SourceCommit = "wrong" }, now).MayBenchmark ||
            !JJ.JewelCad.Domain.Generation.GenerationReadiness.Review(model.Id, env, approval, now).MayBenchmark)
            throw new Exception("Generation readiness failed closed/open fixture contract.");
        var coloured = Encoding.UTF8.GetBytes("v 0 0 0 1 0 0\nv 1 0 0 0 1 0\nv 0 1 0 0 0 1\nvt 0 0\nvn 0 0 1\nmtllib https://never-follow.invalid/file\nf 1/1/1 2/1/1 3/1/1\n");
        try { _ = GeneratedObjMesh.Normalize(coloured); throw new Exception("Appearance discarded without consent."); }
        catch (InvalidDataException) { }
        var normalized = GeneratedObjMesh.Normalize(coloured, true);
        if (!normalized.SequenceEqual(GeneratedObjMesh.Normalize(normalized))) throw new Exception("Appearance normalization is not idempotent.");
        try { _ = GeneratedObjMesh.Normalize(Encoding.UTF8.GetBytes("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1/1 2/1 3/1\n"), true); throw new Exception("Missing texture reference accepted."); }
        catch (InvalidDataException) { }
    }

    private sealed class Adapter(AiModelRegistration model) : IMeshGenerationAdapter
    {
        public string ProviderId => model.ProviderId; public AiModelRegistration Model => model;
        public IReadOnlyCollection<string> ApprovedDownloadHosts => new[] { "result.example" };
        public Uri Url { get; set; } = new("https://result.example/model.obj"); public bool NeverCompletes { get; set; }
        public int CancelCalls { get; private set; } public int SubmitCalls { get; private set; }
        public Task<string> SubmitAsync(MeshGenerationRequest request, CancellationToken token) { SubmitCalls++; return Task.FromResult("fixture-job"); }
        public Task<MeshGenerationStatus> PollAsync(string jobId, CancellationToken token) => NeverCompletes
            ? new TaskCompletionSource<MeshGenerationStatus>().Task : Task.FromResult(new MeshGenerationStatus(jobId, MeshGenerationState.Succeeded, 1, Url, "obj"));
        public Task CancelAsync(string jobId, CancellationToken token) { CancelCalls++; return Task.CompletedTask; }
    }
}
