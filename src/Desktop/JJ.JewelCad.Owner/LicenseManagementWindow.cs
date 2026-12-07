using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using JJ.JewelCad.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace JJ.JewelCad.Owner;

/// <summary>Owner-only server-authorized licensing console. No SQL, server key or signing key in the desktop.</summary>
public sealed class LicenseManagementWindow : Window
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private readonly SupabaseOptions _options;
    private string? _token;
    private int _pageOffset;
    private bool _busy;
    private DateTimeOffset _sessionExpires;
    private readonly System.Windows.Threading.DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly StackPanel _login = new();
    private readonly StackPanel _passwordPanel = new();
    private readonly StackPanel _management = new();
    private readonly TabControl _console = new() { Margin = new Thickness(0, 16, 0, 0) };
    private readonly PasswordBox _password = new() { MaxLength = 72 };
    private readonly PasswordBox _current = new() { MaxLength = 72 };
    private readonly PasswordBox _newPassword = new() { MaxLength = 72 };
    private readonly PasswordBox _confirm = new() { MaxLength = 72 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10) };
    private readonly DataGrid _devices = new() { IsReadOnly = true, AutoGenerateColumns = true, Height = 230, SelectionMode = DataGridSelectionMode.Single };
    private readonly DataGrid _keys = new() { IsReadOnly = true, AutoGenerateColumns = true, Height = 130, SelectionMode = DataGridSelectionMode.Single };
    private readonly TextBox _audit = new() { IsReadOnly = true, AcceptsReturn = true, Height = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ComboBox _months = new() { ItemsSource = new[] { 1, 3, 6, 12 }, SelectedIndex = 0 };
    private readonly TextBox _reason = new() { MaxLength = 1000 };
    private readonly TextBox _expiry = new() { Text = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromMinutes(330)).AddMonths(1).ToString("O") };
    private readonly PasswordBox _generated = new();

    public LicenseManagementWindow(IOptions<SupabaseOptions> options)
    {
        _options = options.Value;
        Title = "JJ-JEWEL-OWNER";
        SetResourceReference(BackgroundProperty, "SurfaceBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
        FontSize = 14;
        Width = 1100;
        Height = 850;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new StackPanel { Margin = new Thickness(24) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text = "JJ-JEWEL · Owner license management", FontSize = 24 });
        panel.Children.Add(_status);
        panel.Children.Add(_login);
        _console.Items.Add(new TabItem { Header = "Dashboard · PCs & plans", Content = _management });
        _console.Items.Add(new TabItem { Header = "Settings · Security", Content = _passwordPanel });
        panel.Children.Add(_console);
        _login.MaxWidth = 520;
        _login.HorizontalAlignment = HorizontalAlignment.Left;
        _login.MinWidth = 400;
        Label(_login, "Owner password (server checked; five failures lock login for 15 minutes)");
        _login.Children.Add(_password);
        Button(_login, "Unlock Owner console", async () =>
        {
            var password = _password.Password;
            _password.Clear();
            var result = await RequestAsync("owner-login", new { password });
            _token = result.GetProperty("token").GetString();
            _sessionExpires = result.GetProperty("expiresAt").GetDateTimeOffset();
            _login.Visibility = Visibility.Collapsed;
            _console.Visibility = Visibility.Visible;
            _console.SelectedIndex = 0;
            _passwordPanel.Visibility = Visibility.Visible;
            _management.Visibility = Visibility.Visible;
            _status.Text = "Welcome back · Owner dashboard · session valid for 15 minutes";
            await RefreshAsync();
        });
        Label(_passwordPanel, "Change Owner password (revokes all Owner sessions)");
        Label(_passwordPanel, "Current password"); _passwordPanel.Children.Add(_current);
        Label(_passwordPanel, "New password — 12–72 characters, at most 72 UTF-8 bytes"); _passwordPanel.Children.Add(_newPassword);
        Label(_passwordPanel, "Confirm new password"); _passwordPanel.Children.Add(_confirm);
        Button(_passwordPanel, "Change password and lock", async () =>
        {
            if (_newPassword.Password != _confirm.Password) throw new InvalidOperationException("password.confirmation_mismatch");
            var body = new { password = _current.Password, newPassword = _newPassword.Password };
            _current.Clear(); _newPassword.Clear(); _confirm.Clear();
            await RequestAsync("owner-password", body);
            Lock();
            _status.Text = "Password changed. All Owner sessions revoked; sign in again.";
        });
        Button(_passwordPanel, "Lock / sign out", async () =>
        {
            try { await RequestAsync("owner-logout", new { }); }
            finally { Lock(); }
        });
        Button(_management, "Settings · Change password", () =>
        {
            _console.SelectedIndex = 1;
            return Task.CompletedTask;
        });
        Button(_management, "Lock / sign out", async () =>
        {
            try { await RequestAsync("owner-logout", new { }); }
            finally { Lock(); }
        });
        Label(_management, "Registered PCs — select a row before granting/editing/removing/banning. Refresh after each edit.");
        _management.Children.Add(_devices);
        Button(_management, "Refresh PCs, keys and audit", RefreshAsync);
        Button(_management, "Previous 100 PCs / keys", async () => { _pageOffset = Math.Max(0, _pageOffset - 100); await RefreshAsync(); });
        Button(_management, "Next 100 PCs / keys", async () => { _pageOffset = Math.Min(1000000, _pageOffset + 100); await RefreshAsync(); });
        Label(_management, "Plan duration in calendar months"); _management.Children.Add(_months);
        Label(_management, "Required audit reason"); _management.Children.Add(_reason);
        Button(_management, "Activate / replace selected PC plan", () => DeviceActionAsync("owner-grant"));
        Label(_management, "Expiry edit (IST by default; ISO 8601, optional explicit offset)"); _management.Children.Add(_expiry);
        Button(_management, "Edit selected PC expiry", () => DeviceActionAsync("owner-edit-expiry"));
        Button(_management, "Remove selected PC plan", () => DeviceActionAsync("owner-remove"));
        Button(_management, "Ban selected PC", () => DeviceActionAsync("owner-ban"));
        Button(_management, "Unban selected PC (does not reactivate plan)", () => DeviceActionAsync("owner-unban"));
        Button(_management, "Recover lost device proof for 15 minutes (same hardware only)", () => DeviceActionAsync("owner-recover-device"));
        Button(_management, "Allow hardware rebind for 15 minutes (existing device proof required)", () => DeviceActionAsync("owner-allow-hardware-update"));
        Button(_management, "Generate single-use activation key", async () =>
        {
            var result = await RequestAsync("owner-generate-key", new { months = (int)_months.SelectedItem, reason = _reason.Text.Trim() });
            _generated.Password = result.GetProperty("activationKey").GetString() ?? "";
            _status.Text = "Key generated. Copy it now; the server stores only its hash and cannot show it again.";
            await RefreshAsync();
        });
        _management.Children.Add(_generated);
        Button(_management, "Copy newly generated key", () =>
        {
            if (_generated.Password.Length > 0) Clipboard.SetText(_generated.Password);
            _generated.Clear();
            _status.Text = "Key copied and cleared from the console. Clipboard history is controlled by Windows.";
            return Task.CompletedTask;
        });
        Label(_management, "Recent keys (hashes and plaintext are never listed)"); _management.Children.Add(_keys);
        Button(_management, "Disable selected unused key", async () =>
        {
            if (_keys.SelectedItem is not KeyRow row) throw new InvalidOperationException("key.select_required");
            if (MessageBox.Show("Disable this unused key?", "Confirm", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            await RequestAsync("owner-disable-key", new { keyId = row.Id, reason = _reason.Text.Trim() });
            await RefreshAsync();
        });
        Label(_management, "Recent immutable audit entries"); _management.Children.Add(_audit);
        panel.Children.Add(new TextBlock { Text = "License administration only — no arbitrary Supabase SQL, project secrets or infrastructure controls.\nSupport: yashdeep.sharma2@gmail.com · +919509695161 (WhatsApp)", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0) });
        Lock();
        _timer.Tick += (_, _) => { if (_token is not null && DateTimeOffset.UtcNow >= _sessionExpires) Lock(); };
        _timer.Start();
        Closed += (_, _) => { _timer.Stop(); _token = null; _http.Dispose(); };
    }

    private void Lock()
    {
        _pageOffset = 0;
        _token = null; _generated.Clear(); _password.Clear(); _current.Clear(); _newPassword.Clear(); _confirm.Clear();
        _login.Visibility = Visibility.Visible;
        _console.Visibility = Visibility.Collapsed;
        _passwordPanel.Visibility = Visibility.Collapsed;
        _management.Visibility = Visibility.Collapsed;
        _devices.ItemsSource = null; _keys.ItemsSource = null; _audit.Clear();
        _status.Text = "Owner password required. No management data is loaded while locked.";
    }

    private async Task DeviceActionAsync(string action)
    {
        if (_devices.SelectedItem is not DeviceRow row) throw new InvalidOperationException("device.select_required");
        if (MessageBox.Show($"{action} for PC {row.DeviceId}?", "Confirm audited action", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var expiryText = _expiry.Text.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(expiryText, @"(Z|[+-]\d{2}:\d{2})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) expiryText += "+05:30";
        if (!DateTimeOffset.TryParse(expiryText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out var expiresAt)) throw new InvalidOperationException("expiry.invalid");
        await RequestAsync(action, new { deviceId = row.DeviceId, revision = row.Revision, months = (int)_months.SelectedItem, expiresAt, reason = _reason.Text.Trim() });
        await RefreshAsync();
        _status.Text = "Server accepted the change. Refreshed current revisions.";
    }

    private async Task RefreshAsync()
    {
        var result = await RequestAsync("owner-list", new { offset = _pageOffset });
        _devices.ItemsSource = result.GetProperty("devices").EnumerateArray().Select(row => new DeviceRow(
            row.GetProperty("device_id").GetString()!, row.GetProperty("user_id").GetString()!,
            row.GetProperty("plan_id").GetString(), row.GetProperty("status").GetString()!,
            row.GetProperty("expires_at").ValueKind == JsonValueKind.Null ? null : JJ.JewelCad.Licensing.MachineLicenseClient.FormatIst(row.GetProperty("expires_at").GetDateTimeOffset()),
            row.GetProperty("banned").GetBoolean(), row.GetProperty("trial_used").GetBoolean(), row.GetProperty("revision").GetInt64(),
            row.TryGetProperty("hardware_hashes", out var hashes) ? hashes.ToString() : "Legacy binding")).ToArray();
        _keys.ItemsSource = result.GetProperty("keys").EnumerateArray().Select(row => new KeyRow(
            row.GetProperty("id").GetString()!, row.GetProperty("months").GetInt32(), row.GetProperty("disabled").GetBoolean(), row.GetProperty("redeemed_at").ValueKind == JsonValueKind.Null ? "Unused" : JJ.JewelCad.Licensing.MachineLicenseClient.FormatIst(row.GetProperty("redeemed_at").GetDateTimeOffset()))).ToArray();
        var audit = System.Text.Json.Nodes.JsonNode.Parse(result.GetProperty("audit").GetRawText());
        FormatDatesIst(audit);
        _audit.Text = audit?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "[]";
    }

    private static void FormatDatesIst(System.Text.Json.Nodes.JsonNode? node)
    {
        if (node is System.Text.Json.Nodes.JsonObject obj)
        {
            foreach (var item in obj.ToArray())
            {
                if (item.Key.EndsWith("_at", StringComparison.Ordinal) && item.Value is System.Text.Json.Nodes.JsonValue value &&
                    value.TryGetValue<string>(out var text) && DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
                    obj[item.Key] = JJ.JewelCad.Licensing.MachineLicenseClient.FormatIst(date);
                else FormatDatesIst(item.Value);
            }
        }
        else if (node is System.Text.Json.Nodes.JsonArray array)
            foreach (var child in array) FormatDatesIst(child);
    }

    private async Task<JsonElement> RequestAsync(string action, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(_options.ProjectUrl!.TrimEnd('/') + "/"), "functions/v1/license-api"));
        request.Headers.TryAddWithoutValidation("apikey", _options.PublicKey);
        request.Content = JsonContent.Create(new { action, body, ownerToken = _token });
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("server.unavailable");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = document.RootElement.Clone();
        if (result.TryGetProperty("error", out var error))
        {
            var code = error.GetString();
            if (code == "owner.session_required") Lock();
            throw new InvalidOperationException(code ?? "server.rejected");
        }
        return result;
    }

    private void Button(Panel panel, string label, Func<Task> action)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 8, 0, 4), Padding = new Thickness(8) };
        button.Click += async (_, _) =>
        {
            if (_busy) return;
            _busy = true; button.IsEnabled = false;
            try { await action(); }
            catch (InvalidOperationException exception)
            {
                _status.Text = exception.Message switch
                {
                    "owner.denied" => "Password not accepted. Use your current Owner password; changing it is optional in Settings.",
                    "owner.rate_limited" => "Too many failed attempts. Wait 15 minutes before trying again.",
                    "owner.session_required" => "Your session expired. Unlock the console again.",
                    _ => "Not accepted: " + exception.Message
                };
            }
            catch { _status.Text = "Request failed. No success is assumed; refresh server state before retrying."; }
            finally { _busy = false; button.IsEnabled = true; }
        };
        panel.Children.Add(button);
    }

    private static void Label(Panel panel, string text) => panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) });
    private sealed record DeviceRow(string DeviceId, string BindingId, string? Plan, string Status, string? ExpiresAt, bool Banned, bool TrialUsed, long Revision, string HardwareHashes);
    private sealed record KeyRow(string Id, int Months, bool Disabled, string RedeemedAt);
}
