using JJ.JewelCad.Application.Services;
using JJ.JewelCad.Domain;

// Exercise the actual constructor used by Customer dependency injection, not a copied fixture.
Console.WriteLine("Constructing built-in ornament template libraries…");
var first = new OrnamentTemplateLibrary();
var second = new OrnamentTemplateLibrary();
if (first.All.Count != 17) throw new InvalidOperationException("Expected all 17 shipped ornament templates.");
var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var template in first.All)
{
    Console.WriteLine($"Checking {template.TemplateId}: {template.Name}");
    if (!Guid.TryParseExact(template.TemplateId, "N", out _) || !ids.Add(template.TemplateId))
        throw new InvalidOperationException($"Invalid or duplicate built-in id: {template.Name}");
    if (!template.IsBuiltIn || template.Validate() is not null)
        throw new InvalidOperationException($"Invalid built-in template: {template.Name}: {template.Validate()}");
    if (second.Get(template.TemplateId).Name != template.Name)
        throw new InvalidOperationException("Built-in template identity changed between library instances.");
    foreach (var component in template.Components)
        if (component.BuildConfiguration() is null)
            throw new InvalidOperationException($"Cannot reconstruct configuration: {template.Name}");
}
// Fix the shipped data, never relax the domain's identifier validation to accept slugs.
try
{
    var valid = first.All[0];
    _ = new OrnamentTemplate("builtin-invalid-slug", valid.Name, valid.Category,
        valid.OrnamentCategory, valid.Components, isBuiltIn: true);
    throw new InvalidOperationException("Malformed template id was accepted.");
}
catch (DomainValidationException) { }
Console.WriteLine("PASS: 17 built-in templates construct, validate and retain unique stable IDs; malformed IDs remain rejected.");

// Exercise production command notification code with the same mutual dependency
// pattern as the workspace. Fail before overflowing the test process's stack.
var commandA = new JJ.JewelCad.Presentation.AsyncRelayCommand(_ => Task.CompletedTask);
var commandB = new JJ.JewelCad.Presentation.AsyncRelayCommand(_ => Task.CompletedTask);
var notifications = 0;
commandA.CanExecuteChanged += (_, _) =>
{
    if (++notifications > 10) throw new InvalidOperationException("Recursive command notification cycle.");
    commandB.RaiseCanExecuteChanged();
};
commandB.CanExecuteChanged += (_, _) =>
{
    if (++notifications > 10) throw new InvalidOperationException("Recursive command notification cycle.");
    commandA.RaiseCanExecuteChanged();
};
commandA.RaiseCanExecuteChanged();
if (notifications != 2) throw new InvalidOperationException("Expected one broadcast per command in the cycle.");
commandA.RaiseCanExecuteChanged();
if (notifications != 4) throw new InvalidOperationException("Later notifications must not be suppressed.");
await commandA.ExecuteAsync();
if (notifications != 8 || commandA.IsRunning)
    throw new InvalidOperationException("Command execution must still notify start/finish and clear running state.");
var throwing = new JJ.JewelCad.Presentation.AsyncRelayCommand(_ => Task.CompletedTask);
EventHandler failure = (_, _) => throw new InvalidOperationException("Expected subscriber failure");
throwing.CanExecuteChanged += failure;
try { throwing.RaiseCanExecuteChanged(); }
catch (InvalidOperationException) { }
throwing.CanExecuteChanged -= failure;
var recovered = false;
throwing.CanExecuteChanged += (_, _) => recovered = true;
throwing.RaiseCanExecuteChanged();
if (!recovered) throw new InvalidOperationException("Notification guard was not reset after subscriber failure.");
Console.WriteLine("PASS: cyclic command notifications terminate, later/execution notifications work, and guards reset after subscriber failure.");

WorkspacePolicyChecks.Run();
ViewportLifecycleChecks.Run();
DeploymentConfigurationChecks.Run();
LocalAiContextChecks.Run();

ViewportContextGestureChecks.Run();

ViewportInputHintChecks.Run();

NativeRuntimePolicyChecks.Run();

IntelligentCommandContextChecks.Run();

IpcJsonFrameChecks.Run();

WindowPlacementChecks.Run();

IpcContractChecks.Run();

MeasurementUnitChecks.Run();

NativeHistoryPreflightChecks.Run();

SettingCatalogueChecks.Run();
AutomationSafetyChecks.Run();
ValidationRecoveryChecks.Run();
try { OwnerLifecycleChecks.Run(); }
catch (Exception e) { Console.WriteLine("::error::Owner lifecycle regression: " + e.ToString().Replace("\r", " ").Replace("\n", " ")); throw; }
try { ProjectPersistenceChecks.Run(); }
catch (Exception e) { Console.WriteLine("::error::Project persistence regression: " + e.ToString().Replace("\r", " ").Replace("\n", " ")); throw; }
ReferenceEvidenceChecks.Run();
await ProviderControlChecks.RunAsync();

SingleInstanceChecks.Run();

LibrarySafetyChecks.Run();
await ProviderProtocolChecks.RunAsync();

await HostedProviderChecks.RunAsync();

AiPlanBoundaryChecks.Run();

GemstonePersistenceChecks.Run();

try { await ModelFrameworkChecks.RunAsync(); }
catch (Exception error)
{
    // This harness is synthetic/offline only. Publish a bounded assertion diagnostic
    // because remote log-archive access may be unavailable; never use live credentials here.
    var detail = (error.GetType().Name + ": " + error.Message + " " + error.StackTrace).Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");
    if (detail.Length > 3000) detail = detail[..3000];
    Console.WriteLine("::error title=Synthetic model-framework regression::" + detail);
    throw;
}

try { await MachineVerificationChecks.RunAsync(); }
catch (Exception e) { Console.WriteLine("::error::Machine verification regression: " + e.GetType().Name + ": " + e.Message.Replace("\r", " ").Replace("\n", " ")); throw; }

await DiagnosticsPrivacyChecks.RunAsync();
