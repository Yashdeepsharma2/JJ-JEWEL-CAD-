using System.Security.Cryptography;
using System.Text.Json;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Domain.AiDesign;
using JJ.JewelCad.Infrastructure.Configuration;
using JJ.JewelCad.Infrastructure.Http;
using JJ.JewelCad.Security.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.AI.RhinoBridge;

/// <summary>Native runtime adapter over the SAME source provider/parser/DPAPI implementations, not a second protocol.</summary>
public sealed class RhinoAiBridge : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly ISecretStore _secrets;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _requests = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 8,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JJ-JEWEL-CAD", "RhinoAiProviders.json");
    public RhinoAiBridge()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Native AI credentials require Windows current-user DPAPI.");
        _secrets = new WindowsDpapiSecretStore();
        var services = new ServiceCollection();
        services.AddHttpClient("JewelCad.AI", client => client.Timeout = TimeSpan.FromSeconds(45))
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .AddHttpMessageHandler(() => new BoundedProviderResponseHandler());
        services.AddSingleton<HttpJsonClientFactory>();
        _services = services.BuildServiceProvider();
    }
    public AiProviderOptions LoadConfiguration()
    {
        if (!File.Exists(_path)) return new AiProviderOptions();
        if (new FileInfo(_path).Length > 64_000) throw new InvalidDataException("Provider configuration exceeds its size limit.");
        var options = JsonSerializer.Deserialize<AiProviderOptions>(File.ReadAllText(_path), Json) ?? throw new InvalidDataException("Invalid provider configuration.");
        Validate(options); return options;
    }
    public async Task SavePrimaryConfigurationAsync(string endpoint, string model, string credential, CancellationToken cancellationToken,
        string wireProtocol = AiProviderWireProtocol.OpenAiChat, string accountId = "", string pinnedProvider = "", int maximumOutputTokens = 4096)
    {
        if (!await _requests.WaitAsync(0, cancellationToken).ConfigureAwait(false)) throw new InvalidOperationException("A native AI request/configuration save is pending.");
        try { await SavePrimaryCoreAsync(endpoint, model, credential, cancellationToken, wireProtocol, accountId, pinnedProvider, maximumOutputTokens).ConfigureAwait(false); }
        finally { _requests.Release(); }
    }
    private async Task SavePrimaryCoreAsync(string endpoint, string model, string credential, CancellationToken cancellationToken,
        string wireProtocol, string accountId, string pinnedProvider, int maximumOutputTokens)
    {
        var options = LoadConfiguration();
        var previous = options.Providers.SingleOrDefault(p => p.Id == "rhino-primary");
        var primary = new AiProviderEndpointOptions {
            Id = "rhino-primary", DisplayName = "Configured " + wireProtocol + " provider", Endpoint = endpoint.Trim(), Model = model.Trim(),
            WireProtocol = wireProtocol, AccountId = accountId.Trim(), PinnedProvider = pinnedProvider.Trim(), MaximumOutputTokens = maximumOutputTokens,
            SecretReference = string.IsNullOrWhiteSpace(credential) ? previous?.SecretReference ?? string.Empty : "ai/rhino-primary/" + Guid.NewGuid().ToString("N"), Enabled = true };
        if ((previous is null || !string.Equals(previous.Endpoint, primary.Endpoint, StringComparison.Ordinal) ||
            previous.WireProtocol != primary.WireProtocol || previous.AccountId != primary.AccountId) && string.IsNullOrWhiteSpace(credential))
            throw new InvalidDataException("A new endpoint/protocol/account requires an explicit credential; an old provider credential will not be rebound silently.");
        if (credential.Length > 4096 || credential.Any(char.IsControl)) throw new ArgumentException("Credential is excessive or contains control characters.");
        options.Providers.RemoveAll(p => p.Id == "rhino-primary"); options.Providers.Add(primary); Validate(options);
        // Each new key gets a new reference. Failed config publication cannot bind the old endpoint to a new key.
        if (!string.IsNullOrWhiteSpace(credential))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(credential);
            try { await _secrets.SaveAsync(primary.SecretReference, bytes, cancellationToken).ConfigureAwait(false); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(options, Json), cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested(); File.Move(temporary, _path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        // Old or unpublished credentials remain encrypted and unreferenced; cleanup requires a separate deliberate workflow.
    }

    public async Task<JewelleryDesignSpecification> ProposeAsync(string providerId, string modelId, string expectedEndpoint, string prompt,
        Guid designId, bool consent, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        cancellationToken = linked.Token;
        if (!await _requests.WaitAsync(0, cancellationToken).ConfigureAwait(false)) throw new InvalidOperationException("Another native AI proposal is pending.");
        try
        {
            var configuration = LoadConfiguration();
            if (!configuration.Providers.Any(p => p.Enabled && p.Id == providerId && p.Model == modelId && p.Endpoint == expectedEndpoint))
                throw new InvalidOperationException("Provider configuration changed. Re-select and consent again.");
            var service = new JewelleryProposalService(Options.Create(configuration), _secrets, _services.GetRequiredService<HttpJsonClientFactory>());
            return await service.ProposeAsync(providerId, modelId, prompt, designId, consent, cancellationToken).ConfigureAwait(false);
        }
        finally { _requests.Release(); }
    }
    public async Task<JJ.JewelCad.AI.NativeToolProposal> ProposeToolAsync(string providerId, string modelId, string expectedEndpoint,
        string prompt, bool consent, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        if (!await _requests.WaitAsync(0, linked.Token).ConfigureAwait(false)) throw new InvalidOperationException("Another native AI proposal is pending.");
        try
        {
            var configuration = LoadConfiguration();
            if (!configuration.Providers.Any(p => p.Enabled && p.Id == providerId && p.Model == modelId && p.Endpoint == expectedEndpoint))
                throw new InvalidOperationException("Provider configuration changed; reselect and consent.");
            var service = new JewelleryProposalService(Options.Create(configuration), _secrets, _services.GetRequiredService<HttpJsonClientFactory>());
            return await service.ProposeToolAsync(providerId, modelId, prompt, consent, linked.Token).ConfigureAwait(false);
        }
        finally { _requests.Release(); }
    }
    public async Task<JJ.JewelCad.AI.JewelleryVisionAnalysis> AnalyzeImagesAsync(string providerId,string modelId,string expectedEndpoint,
        string prompt,IReadOnlyList<JJ.JewelCad.AI.JewelleryVisionReference> images,bool consent,CancellationToken cancellationToken)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,_lifetime.Token);
        if(!await _requests.WaitAsync(0,linked.Token).ConfigureAwait(false))throw new InvalidOperationException("Another native AI request is pending.");
        try
        {
            var config=LoadConfiguration();
            if(!config.Providers.Any(p=>p.Enabled&&p.Id==providerId&&p.Model==modelId&&p.Endpoint==expectedEndpoint))throw new InvalidOperationException("Provider changed; reselect and reconsent.");
            var service=new JewelleryProposalService(Options.Create(config),_secrets,_services.GetRequiredService<HttpJsonClientFactory>());
            return await service.AnalyzeImagesAsync(providerId,modelId,prompt,images,consent,linked.Token).ConfigureAwait(false);
        }
        finally{_requests.Release();}
    }
    public async Task<JJ.JewelCad.AI.JewelleryInspectionExplanation> ExplainInspectionAsync(string providerId,string modelId,string expectedEndpoint,string evidence,bool consent,CancellationToken cancellationToken)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,_lifetime.Token);
        if(!await _requests.WaitAsync(0,linked.Token).ConfigureAwait(false))throw new InvalidOperationException("Another native AI request is pending.");
        try
        {
            var config=LoadConfiguration();if(!config.Providers.Any(p=>p.Enabled&&p.Id==providerId&&p.Model==modelId&&p.Endpoint==expectedEndpoint))throw new InvalidOperationException("Provider changed; reselect and reconsent.");
            var service=new JewelleryProposalService(Options.Create(config),_secrets,_services.GetRequiredService<HttpJsonClientFactory>());
            return await service.ExplainInspectionAsync(providerId,modelId,evidence,consent,linked.Token).ConfigureAwait(false);
        }
        finally{_requests.Release();}
    }
    public async Task<JJ.JewelCad.Domain.Rendering.VisualizationConfiguration> ProposeVisualizationAsync(string providerId,string modelId,string expectedEndpoint,string prompt,bool consent,CancellationToken cancellationToken)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,_lifetime.Token);
        if(!await _requests.WaitAsync(0,linked.Token).ConfigureAwait(false))throw new InvalidOperationException("Another native AI request is pending.");
        try
        {
            var config=LoadConfiguration();if(!config.Providers.Any(p=>p.Enabled&&p.Id==providerId&&p.Model==modelId&&p.Endpoint==expectedEndpoint))throw new InvalidOperationException("Provider changed; reselect and reconsent.");
            var service=new JewelleryProposalService(Options.Create(config),_secrets,_services.GetRequiredService<HttpJsonClientFactory>());
            return await service.ProposeVisualizationAsync(providerId,modelId,prompt,consent,linked.Token).ConfigureAwait(false);
        }
        finally{_requests.Release();}
    }
    public async Task<JJ.JewelCad.AI.AnimationStudioSuggestion> ProposeAnimationAsync(string providerId,string modelId,string expectedEndpoint,string prompt,bool consent,CancellationToken cancellationToken)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,_lifetime.Token);
        if(!await _requests.WaitAsync(0,linked.Token).ConfigureAwait(false))throw new InvalidOperationException("Another native AI request is pending.");
        try
        {
            var config=LoadConfiguration();if(!config.Providers.Any(p=>p.Enabled&&p.Id==providerId&&p.Model==modelId&&p.Endpoint==expectedEndpoint))throw new InvalidOperationException("Provider changed; reselect and reconsent.");
            var service=new JewelleryProposalService(Options.Create(config),_secrets,_services.GetRequiredService<HttpJsonClientFactory>());
            return await service.ProposeAnimationAsync(providerId,modelId,prompt,consent,linked.Token).ConfigureAwait(false);
        }
        finally{_requests.Release();}
    }
    public async Task ConfigureVisionAsync(string id,string model,string endpoint,string documentationUrl,bool enabled,CancellationToken token)
    {
        if(enabled&&(!Uri.TryCreate(documentationUrl,UriKind.Absolute,out var evidence)||evidence.Scheme!="https"||evidence.UserInfo.Length!=0||documentationUrl.Length>2000))throw new ArgumentException("HTTPS documentation URL required. Operator must verify this exact provider/model supports OpenAI-compatible inline image_url content.");
        if(!await _requests.WaitAsync(0,token).ConfigureAwait(false))throw new InvalidOperationException("A request is pending.");
        try
        {
            var options=LoadConfiguration();var provider=options.Providers.SingleOrDefault(p=>p.Id==id&&p.Model==model&&p.Endpoint==endpoint)??throw new InvalidOperationException("Provider changed.");
            provider.VisionEnabled=enabled;provider.VisionDocumentationUrl=enabled?documentationUrl:string.Empty;
            var temporary=_path+".tmp-"+Guid.NewGuid().ToString("N");
            try{Directory.CreateDirectory(Path.GetDirectoryName(_path)!);await File.WriteAllTextAsync(temporary,JsonSerializer.Serialize(options,Json),token).ConfigureAwait(false);token.ThrowIfCancellationRequested();File.Move(temporary,_path,true);}
            finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
        finally{_requests.Release();}
    }
    private static void Validate(AiProviderOptions options)
    {
        if (options.Providers is null || options.Providers.Count > 8 || options.Providers.Any(p => p is null) ||
            options.Providers.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != options.Providers.Count)
            throw new InvalidDataException("Provider list must contain at most eight unique entries.");
        foreach (var p in options.Providers)
        {
            _ = AiProviderWireProtocol.ValidateEndpoint(p);
            if (string.IsNullOrWhiteSpace(p.Id) || p.Id.Length > 80 || string.IsNullOrWhiteSpace(p.Model) || p.Model.Length > 200 ||
                string.IsNullOrWhiteSpace(p.SecretReference) || p.SecretReference.Length > 256 || string.IsNullOrWhiteSpace(p.Endpoint) || p.Endpoint.Length > 2000 ||
                string.IsNullOrWhiteSpace(p.DisplayName) || p.DisplayName.Length > 200 || p.Id.Any(char.IsControl) || p.Model.Any(char.IsControl) ||
                !Uri.TryCreate(p.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new InvalidDataException("Provider requires bounded IDs/model/reference and a qualified HTTPS protocol endpoint without credentials/query/fragment.");
        }
    }
    public void Dispose() { _lifetime.Cancel(); _services.Dispose(); }
}

internal sealed class BoundedProviderResponseHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            const int maximum = 256_000;
            if (response.Content.Headers.ContentLength > maximum) throw new InvalidDataException("Provider response exceeds size limit.");
            using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var output = new MemoryStream(); var buffer = new byte[8192]; int count;
            while ((count = await input.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) != 0)
            { if (output.Length + count > maximum) throw new InvalidDataException("Provider response exceeds size limit."); await output.WriteAsync(buffer, 0, count, cancellationToken).ConfigureAwait(false); }
            var replacement = new ByteArrayContent(output.ToArray());
            foreach (var header in response.Content.Headers) replacement.Headers.TryAddWithoutValidation(header.Key, header.Value);
            response.Content.Dispose(); response.Content = replacement; return response;
        }
        catch { response.Dispose(); throw; }
    }
}
