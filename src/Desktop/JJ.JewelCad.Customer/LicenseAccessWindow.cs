using System.Windows;
using System.Windows.Controls;
using JJ.JewelCad.Licensing;

namespace JJ.JewelCad.Customer;

/// <summary>Optional accountless plan window opened from the workspace.</summary>
public sealed class LicenseAccessWindow : Window
{
    private readonly MachineLicenseClient _machine;
    private readonly PasswordBox _activation = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) };
    private readonly TextBlock _device = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _actions = new();
    private readonly CancellationTokenSource _lifetime = new();
    private bool _busy;
    private bool _closed;

    public LicenseAccessWindow(MachineLicenseClient machine, JJ.JewelCad.Application.Abstractions.IMachineIdentityService hardware)
    {
        _machine = machine;
        Title = "JJ-JEWEL-CAD — Machine plan";
        Width = 620;
        SetResourceReference(BackgroundProperty, "SurfaceBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(24) };
        Content = panel;
        panel.Children.Add(new TextBlock { Text = "JJ-JEWEL-CAD · Customer", FontSize = 24 });
        panel.Children.Add(_device);
        panel.Children.Add(_status);
        panel.Children.Add(_actions);
        AddAction("Refresh machine plan", CheckAsync);
        AddAction("Start first-time 1-day trial on this PC", async () =>
        {
            await _machine.RequestAsync("license-trial", null, _lifetime.Token);
            await CheckAsync();
        });
        _actions.Children.Add(new TextBlock { Text = "Single-use activation key", Margin = new Thickness(0, 10, 0, 0) });
        _actions.Children.Add(_activation);
        AddAction("Activate key", async () =>
        {
            var key = _activation.Password.Trim();
            _activation.Clear();
            await _machine.RequestAsync("license-activate", key, _lifetime.Token);
            await CheckAsync();
        });
        AddAction("Export redacted support diagnostics", ExportDiagnosticsAsync);
        panel.Children.Add(new TextBlock
        {
            Text = "Support: yashdeep.sharma2@gmail.com\nPhone / WhatsApp: +919509695161\nPlans: first-time 1-day trial; 1, 3, 6 or 12 calendar months.\nPlan provisioning is server-controlled; no plan is granted by this screen. Verification refreshes about every 15 seconds. No long offline grace or restart access: a short signed lease is at most 60 seconds; failed verification locks licensed commands. An existing lease cannot be revoked instantly while disconnected.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0)
        });
        Loaded += async (_, _) => await RunAsync(async () =>
        {
            if (Environment.GetCommandLineArgs().Contains("--startup-smoke", StringComparer.Ordinal))
            {
                // Read real host identity but never enroll an ephemeral CI machine or grant a plan.
                var snapshot = await hardware.ReadAsync(_lifetime.Token);
                _device.Text = "Automatic PC ID: " + snapshot.MachineId;
                if (snapshot.Fingerprints.Count < 2) throw new InvalidOperationException("hardware.insufficient_identifiers");
                Title += " · identity-ready";
                _status.Text = "Startup smoke check: IDs collected, no enrollment or plan granted.";
                return;
            }
            await CheckAsync();
        });
        Closed += (_, _) => { _closed = true; _activation.Clear(); _lifetime.Cancel(); };
    }

    public DateTimeOffset VerifiedUntil { get; private set; }
    public event EventHandler? AccessVerified;

    private async Task CheckAsync()
    {
        var plan = await _machine.RequestAsync("license-status", null, _lifetime.Token);
        _device.Text = "Automatic PC ID: " + _machine.MachineId;
        if (plan is null || !_machine.HasVerifiedPlan)
        {
            _status.Text = "No verified active plan for this PC. CAD locked.";
            return;
        }
        VerifiedUntil = plan.VerificationExpiresAt is { } lease && lease < plan.ExpiresAt ? lease : plan.ExpiresAt;
        _status.Text = $"Plan: {plan.PlanId} · expires {MachineLicenseClient.FormatIst(plan.ExpiresAt)}";
        if (!_closed) AccessVerified?.Invoke(this, EventArgs.Empty);
    }

    private Task ExportDiagnosticsAsync()
    {
        if (MessageBox.Show(this, "Export allowlisted licensing diagnostics? No activation key, machine ID, hardware hashes, proof, paths or session tokens are included. Inspect before sharing.", "Redacted support export", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return Task.CompletedTask;
        var picker = new Microsoft.Win32.SaveFileDialog { Title = "New redacted support JSON", FileName = "jewel-licensing-support.json", Filter = "JSON (*.json)|*.json" };
        if (picker.ShowDialog(this) != true || _closed) return Task.CompletedTask;
        var data = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, application = "JJ-JEWEL-CAD", version = typeof(LicenseAccessWindow).Assembly.GetName().Version?.ToString(), outcome = _machine.LastOutcome, hasUsableLease = _machine.HasVerifiedPlan, lastTrustedServerTime = _machine.LastTrustedServerTime, policy = "Online-only startup; at most 60-second in-process lease; verification failure locks; no cached restart access", support = "yashdeep.sharma2@gmail.com / +919509695161" }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        using (var output = new System.IO.FileStream(picker.FileName, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write, System.IO.FileShare.None)) { output.Write(data); output.Flush(true); }
        _status.Text = "Redacted diagnostics exported to a new local file. No upload attempted; report is diagnostic, not entitlement authority.";
        return Task.CompletedTask;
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
        catch (InvalidOperationException exception)
        {
            _status.Text = exception.Message switch
            {
                "trial.already_used" => "This PC has already used its trial. Activate a paid key or contact the Owner.",
                "key.invalid_or_used" or "key.invalid" => "Activation key is invalid, disabled or already used. CAD stays locked.",
                "plan.already_active" => "This PC already has an active plan. Refresh the machine plan.",
                "device.banned" => "This PC is banned. Contact the Owner.",
                "hardware.identifiers_required" or "hardware.insufficient_identifiers" => "Not enough automatic hardware IDs could be read. Contact support; no ID entry or signup is needed.",
                "hardware.already_registered" or "hardware.mismatch_owner_recovery_required" or
                "hardware.ambiguous_owner_recovery_required" or "device.owner_recovery_required" or
                "device.proof_invalid_owner_recovery_required" or "device.recovery_window_expired" =>
                    "This PC needs Owner-authorized hardware/device-proof recovery. CAD stays locked; no customer login is required.",
                _ => "Unable to verify this PC or plan. CAD stays locked. Check your connection or contact support."
            };
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _status.Text = "Unable to verify this PC or plan. CAD stays locked. Check your connection or contact support.";
        }
        finally
        {
            if (_machine.MachineId is { } id) _device.Text = "Automatic PC ID: " + id;
            _busy = false; _actions.IsEnabled = true;
        }
    }
}
