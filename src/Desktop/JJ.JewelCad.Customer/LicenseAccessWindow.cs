using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Licensing;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Customer;

/// <summary>Unlicensed login/plan shell. No CAD workspace is constructed before verified access.</summary>
public sealed class LicenseAccessWindow : Window
{
    private readonly JJ.JewelCad.Infrastructure.Configuration.SupabaseOptions _deployment;
    private readonly IEdgeFunctionClient _functions;
    private readonly IUserSessionService _sessions;
    private readonly IUserIdentityService _identity;
    private readonly IDeviceIdentityService _devices;
    private readonly ILicenseService _licenses;
    private readonly IOptions<LicenseOptions> _options;
    private readonly TextBox _email = new();
    private readonly PasswordBox _password = new();
    private readonly PasswordBox _activation = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) };
    private readonly TextBlock _device = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _actions = new();
    private bool _busy;
    private bool _closed;

    public LicenseAccessWindow(IUserSessionService sessions, IUserIdentityService identity,
        IDeviceIdentityService devices, ILicenseService licenses, IOptions<LicenseOptions> options, IEdgeFunctionClient functions, IOptions<JJ.JewelCad.Infrastructure.Configuration.SupabaseOptions> deployment)
    {
        _deployment = deployment.Value;
        _functions = functions;
        _sessions = sessions;
        _identity = identity;
        _devices = devices;
        _licenses = licenses;
        _options = options;
        Title = "JJ-JEWEL-CAD — Login and plan";
        Width = 580;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(24) };
        Content = panel;
        panel.Children.Add(new TextBlock { Text = "JJ-JEWEL-CAD · Customer", FontSize = 24 });
        panel.Children.Add(_device);
        panel.Children.Add(_status);
        panel.Children.Add(_actions);
        _actions.Children.Add(new TextBlock { Text = "Email" });
        _actions.Children.Add(_email);
        _actions.Children.Add(new TextBlock { Text = "Password", Margin = new Thickness(0, 10, 0, 0) });
        _actions.Children.Add(_password);
        AddAction("Sign in", async () =>
        {
            var password = _password.Password;
            _password.Clear();
            await _sessions.SignInAsync(_email.Text.Trim(), password, CancellationToken.None);
            await CheckAsync();
        });
        AddAction("Create customer account", async () =>
        {
            var password = _password.Password;
            _password.Clear();
            if (password.Length < 12) { _status.Text = "Use at least 12 characters for your new account password."; return; }
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, _deployment.ProjectUrl!.TrimEnd('/') + "/auth/v1/signup");
            request.Headers.TryAddWithoutValidation("apikey", _deployment.PublicKey);
            request.Content = System.Net.Http.Json.JsonContent.Create(new { email = _email.Text.Trim(), password });
            using var response = await http.SendAsync(request);
            _status.Text = response.IsSuccessStatusCode
                ? "Account request submitted. Check your email for confirmation, then sign in. Existing-account details are not disclosed."
                : "Account request was not accepted. Check your email/password or contact support.";
        });
        AddAction("Refresh plan / open licensed workspace", CheckAsync);
        AddAction("Start first-time 1-day trial", async () =>
        {
            if (!HasVerificationKey()) return;
            var device = await _devices.GetCurrentDeviceAsync(CancellationToken.None);
            var response = await _functions.InvokeAsync<object, System.Text.Json.JsonElement>("license-trial", new { deviceId = device.DeviceId }, Guid.NewGuid().ToString("N"), CancellationToken.None);
            if (response.TryGetProperty("error", out var error)) { _status.Text = "Trial not granted: " + error.GetString(); return; }
            await CheckAsync();
        });
        _actions.Children.Add(new TextBlock { Text = "Single-use activation key", Margin = new Thickness(0, 10, 0, 0) });
        _actions.Children.Add(_activation);
        AddAction("Activate key", async () =>
        {
            if (!HasVerificationKey()) return;
            var device = await _devices.GetCurrentDeviceAsync(CancellationToken.None);
            var key = _activation.Password.Trim();
            _activation.Clear();
            var result = await _licenses.ActivateAsync(key, device.DeviceId, CancellationToken.None);
            if (!result.IsSuccess) { _status.Text = "Activation was not accepted. Contact support; CAD remains locked."; return; }
            await CheckAsync();
        });
        AddAction("Sign out", async () =>
        {
            await _sessions.SignOutAsync(CancellationToken.None);
            _status.Text = "Signed out. CAD locked.";
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Support: yashdeep.sharma2@gmail.com\nPhone / WhatsApp: +919509695161\nPlans: first-time 1-day trial; 1, 3, 6 or 12 calendar months.\nPlan provisioning is server-controlled; no plan is granted by this screen.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0)
        });
        Loaded += async (_, _) => await RunAsync(async () =>
        {
            var device = await _devices.GetCurrentDeviceAsync(CancellationToken.None);
            _device.Text = "Device ID: " + device.DeviceId;
            _status.Text = "Sign in to view your plan. Licensed CAD features are locked.";
            if (!HasVerificationKey()) return;
            await CheckAsync();
        });
        Closed += (_, _) => _closed = true;
    }

    public DateTimeOffset VerifiedUntil { get; private set; }
    public event EventHandler? AccessVerified;

    private bool HasVerificationKey()
    {
        if (!string.IsNullOrWhiteSpace(_options.Value.EntitlementVerificationPublicKeySpki)) return true;
        _status.Text = "Licensing service is not configured by the publisher. Login is available; CAD stays locked. No technical keys are required from you. Contact support.";
        return false;
    }

    private async Task CheckAsync()
    {
        if (!HasVerificationKey()) return;
        var identity = await _identity.GetCurrentAsync(CancellationToken.None);
        if (identity is null) { _status.Text = "Sign in first. CAD locked."; return; }
        var device = await _devices.GetCurrentDeviceAsync(CancellationToken.None);
        var plan = await _licenses.GetCurrentEntitlementAsync(identity.Subject, device.DeviceId, CancellationToken.None);
        if (plan is null || !plan.IsUsable(DateTimeOffset.UtcNow, device.DeviceId))
        {
            _status.Text = "No verified active plan for this account and PC. CAD locked.";
            return;
        }
        VerifiedUntil = plan.VerificationExpiresAt is { } lease && lease < plan.ExpiresAt ? lease : plan.ExpiresAt;
        _status.Text = $"Plan: {plan.PlanId} · expires {plan.ExpiresAt:u}";
        if (!_closed) AccessVerified?.Invoke(this, EventArgs.Empty);
    }

    private void AddAction(string label, Func<Task> action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(8) };
        button.Click += async (_, _) => await RunAsync(action);
        _actions.Children.Add(button);
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy || _closed) return;
        _busy = true;
        _actions.IsEnabled = false;
        try { await action(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _status.Text = "Unable to verify sign-in or plan. CAD stays locked. Check your connection or contact support.";
        }
        finally { _busy = false; _actions.IsEnabled = true; }
    }
}
