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
    private readonly JJ.JewelCad.Licensing.OwnerSessionGate _session = new();
    private JJ.JewelCad.Licensing.OwnerSessionGate.Ticket? _loginTicket;
    private readonly TextBox _search = new() { MaxLength = 120 };
    private readonly ComboBox _filter = new() { ItemsSource = new[] { "All", "Active", "Expired", "Revoked", "Suspended", "Banned" }, SelectedIndex = 0 };
    private readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _detail = new() { IsReadOnly = true, AcceptsReturn = true, Height = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBox _report = new() { IsReadOnly = true, AcceptsReturn = true, Height = 150, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private JJ.JewelCad.Licensing.OwnerPageExpirySummary? _expiryReport;
    private readonly TextBox _plans = new() { IsReadOnly = true, AcceptsReturn = true, Height = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private DateTimeOffset? _lastRefresh;
    private int _totalDevices;
    private DateTimeOffset? _keyExpires;
    private bool _closed;
    private int _pageOffset, _keyOffset;
    private bool _busy;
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
        System.Windows.Automation.AutomationProperties.SetAutomationId(this, "OwnerConsole");
        System.Windows.Automation.AutomationProperties.SetAutomationId(_password, "OwnerPassword");
        System.Windows.Automation.AutomationProperties.SetName(_password, "Owner password");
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
        var localLock = new Button { Content = "Lock locally now (cancels pending responses)", Margin = new Thickness(0, 8, 0, 8) };
        localLock.Click += (_, _) => Lock(); panel.Children.Add(localLock);
        panel.Children.Add(_login);
        _console.Items.Add(new TabItem { Header = "Dashboard · PCs & plans", Content = _management });
        _console.Items.Add(new TabItem { Header = "Settings · Security", Content = _passwordPanel });
        var review = new StackPanel();
        Label(review, "Selected PC activity (latest 100) · server audit, not device telemetry or last successful customer sync");
        review.Children.Add(_detail);
        Label(review, "Expiry report · displayed PC page only, next 7 days; no customer usage/last-sync inference"); review.Children.Add(_report);
        Label(review, "Supported fixed plans · immutable definitions; no feature, price or active-entitlement edits");
        review.Children.Add(_plans);
        Button(review, "Review supported plans", async () => { var result = await RequestAsync("owner-plans", new { }); _plans.Text = FormatReview(result); });
        _console.Items.Add(new TabItem { Header = "Activity & plan policy", Content = review });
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
            _session.Unlock(_loginTicket ?? throw new InvalidOperationException("owner.session_invalid"), result.GetProperty("token").GetString() ?? "", result.GetProperty("expiresAt").GetDateTimeOffset(), DateTimeOffset.UtcNow);
            _loginTicket = null;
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
        Button(_passwordPanel, "Export redacted environment diagnostics", ExportDiagnosticsAsync);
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
        _management.Children.Add(_summary);
        Label(_management, "Search device ID / binding ID / plan (literal substring, server-side)"); _management.Children.Add(_search);
        Label(_management, "Status filter (banned PCs excluded from other statuses)"); _management.Children.Add(_filter);
        Button(_management, "Apply search / status", async () => { _pageOffset = 0; await RefreshAsync(); });
        _management.Children.Add(_devices);
        Button(_management, "Review selected PC history", async () =>
        {
            if (_devices.SelectedItem is not DeviceRow row) throw new InvalidOperationException("device.select_required");
            var result = await RequestAsync("owner-device-detail", new { deviceId = row.DeviceId });
            _detail.Text = FormatReview(result); _console.SelectedIndex = 2;
        });
        Button(_management, "Export displayed PC page (private JSON)", ExportPageAsync);
        Button(_management, "Refresh PCs, keys and audit", RefreshAsync);
        Button(_management, "Previous 100 matching PCs", async () => { _pageOffset = Math.Max(0, _pageOffset - 100); await RefreshAsync(); });
        Button(_management, "Next 100 matching PCs", async () => { if (_pageOffset + 100 >= _totalDevices) return; _pageOffset = Math.Min(1000000, _pageOffset + 100); await RefreshAsync(); });
        Label(_management, "Plan duration in calendar months"); _management.Children.Add(_months);
        Label(_management, "Required audit reason"); _management.Children.Add(_reason);
        Label(_management, "Renewal extends from later of NOW/current expiry in IST. Suspension consumes calendar time; it is not a billing pause.");
        Button(_management, "Renew selected PC without discarding remaining time", () => DeviceActionAsync("owner-renew"));
        Button(_management, "Suspend selected active PC plan (not a ban)", () => DeviceActionAsync("owner-suspend"));
        Button(_management, "Reactivate selected suspended plan (original expiry)", () => DeviceActionAsync("owner-reactivate"));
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
            if (!ConfirmAction("Generate a new single-use activation key", null)) return;
            _generated.Clear(); _keyExpires = null;
            var result = await RequestAsync("owner-generate-key", new { months = (int)_months.SelectedItem, reason = RequiredReason() });
            _generated.Password = result.GetProperty("activationKey").GetString() ?? "";
            _keyExpires = DateTimeOffset.UtcNow.AddSeconds(60);
            _status.Text = "Key generated. Console reveal expires in 60 seconds. Copy it now; the server stores only its hash and cannot show it again.";
            await RefreshAsync();
        });
        _management.Children.Add(_generated);
        Button(_management, "Copy newly generated key", () =>
        {
            _session.Capture(DateTimeOffset.UtcNow, true);
            if (_keyExpires is null || DateTimeOffset.UtcNow >= _keyExpires) { _generated.Clear(); _keyExpires = null; throw new InvalidOperationException("key.reveal_expired"); }
            if (_generated.Password.Length > 0) Clipboard.SetText(_generated.Password);
            _generated.Clear(); _keyExpires = null;
            _status.Text = "Key copied and cleared from the console. Clipboard history is controlled by Windows.";
            return Task.CompletedTask;
        });
        Button(_management, "Previous 100 unfiltered keys", async () => { _keyOffset = Math.Max(0, _keyOffset - 100); await RefreshAsync(); });
        Button(_management, "Next 100 unfiltered keys", async () => { if ((_keys.ItemsSource as IEnumerable<KeyRow>)?.Count() < 100) return; _keyOffset = Math.Min(1000000, _keyOffset + 100); await RefreshAsync(); });
        Label(_management, "Recent keys (hashes and plaintext are never listed)"); _management.Children.Add(_keys);
        Button(_management, "Disable selected unused key", async () =>
        {
            if (_keys.SelectedItem is not KeyRow row) throw new InvalidOperationException("key.select_required");
            if (!ConfirmAction("Disable unused key " + row.Id, null)) return;
            await RequestAsync("owner-disable-key", new { keyId = row.Id, reason = RequiredReason() });
            await RefreshAsync();
        });
        Label(_management, "Recent immutable audit entries"); _management.Children.Add(_audit);
        panel.Children.Add(new TextBlock { Text = "License administration only — no arbitrary Supabase SQL, project secrets or infrastructure controls.\nSupport: yashdeep.sharma2@gmail.com · +919509695161 (WhatsApp)", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0) });
        Lock();
        _timer.Tick += (_, _) =>
        {
            if (_session.Token is not null && DateTimeOffset.UtcNow >= _session.ExpiresAt) Lock();
            if (_keyExpires is not null && DateTimeOffset.UtcNow >= _keyExpires) { _generated.Clear(); _keyExpires = null; }
        };
        _timer.Start();
        Closed += (_, _) => { _closed = true; _timer.Stop(); Lock(); _session.Dispose(); _http.Dispose(); };
    }

    private void Lock()
    {
        _pageOffset = 0; _keyOffset = 0;
        _session.Lock(); _loginTicket = null; _keyExpires = null; _lastRefresh = null; _totalDevices = 0;
        _reason.Clear(); _search.Clear(); _filter.SelectedIndex = 0; _detail.Clear(); _plans.Clear(); _report.Clear(); _expiryReport = null; _summary.Text = "Locked";
        _generated.Clear(); _password.Clear(); _current.Clear(); _newPassword.Clear(); _confirm.Clear();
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
        if (!ConfirmAction(action, row)) return;
        var expiresAt = DateTimeOffset.UtcNow;
        if (action == "owner-edit-expiry")
        {
        var expiryText = _expiry.Text.Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(expiryText, @"(Z|[+-]\d{2}:\d{2})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) expiryText += "+05:30";
        if (!DateTimeOffset.TryParse(expiryText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out expiresAt) || expiresAt <= DateTimeOffset.UtcNow) throw new InvalidOperationException("expiry.invalid");
        }
        await RequestAsync(action, new { deviceId = row.DeviceId, revision = row.Revision, months = (int)_months.SelectedItem, expiresAt, reason = RequiredReason() });
        await RefreshAsync();
        _status.Text = "Server accepted the change. Refreshed current revisions.";
    }

    private async Task RefreshAsync()
    {
        // Separate filtered device review from legacy key/audit page. Every response is session-epoch guarded.
        var result = await RequestAsync("owner-review", new { offset = _pageOffset, query = _search.Text.Trim(), status = (string)_filter.SelectedItem });
        var legacy = await RequestAsync("owner-list", new { offset = _keyOffset });
        _totalDevices = result.GetProperty("total").GetInt32();
        _lastRefresh = result.GetProperty("observedAt").GetDateTimeOffset();
        _summary.Text = $"Matching PCs: {_totalDevices}; page {_pageOffset / 100 + 1}; observed {JJ.JewelCad.Licensing.MachineLicenseClient.FormatIst(_lastRefresh.Value)}. Keys are separately unfiltered, page {_keyOffset / 100 + 1}. Not customer-sync telemetry.";
        var deviceRows = result.GetProperty("devices").EnumerateArray().Select(row => new DeviceRow(
            row.GetProperty("device_id").GetString()!, row.GetProperty("user_id").GetString()!,
            row.GetProperty("plan_id").GetString(), row.GetProperty("status").GetString()!,
            row.GetProperty("expires_at").ValueKind == JsonValueKind.Null ? null : JJ.JewelCad.Licensing.MachineLicenseClient.FormatIst(row.GetProperty("expires_at").GetDateTimeOffset()),
            row.GetProperty("banned").GetBoolean(), row.GetProperty("trial_used").GetBoolean(), row.GetProperty("revision").GetInt64(),
            row.TryGetProperty("updated_at", out var updated) ? JJ.JewelCad.Licensing.MachineLicenseClient.FormatIst(updated.GetDateTimeOffset()) : "Unknown",
            row.GetProperty("expires_at").ValueKind == JsonValueKind.Null ? null : row.GetProperty("expires_at").GetDateTimeOffset())).ToArray();
        _devices.ItemsSource = deviceRows;
        _expiryReport = JJ.JewelCad.Licensing.OwnerExpiryReport.Build(deviceRows.Select(r => new JJ.JewelCad.Licensing.OwnerPlanObservation(Enum.Parse<JJ.JewelCad.Domain.EntitlementStatus>(r.Status), r.Banned, r.ExpiryUtc)), _lastRefresh.Value, DateTimeOffset.UtcNow);
        _report.Text = JsonSerializer.Serialize(_expiryReport, new JsonSerializerOptions { WriteIndented = true });
        _keys.ItemsSource = legacy.GetProperty("keys").EnumerateArray().Select(row => new KeyRow(
            row.GetProperty("id").GetString()!, row.GetProperty("months").GetInt32(), row.GetProperty("disabled").GetBoolean(), row.GetProperty("redeemed_at").ValueKind == JsonValueKind.Null ? "Unused" : JJ.JewelCad.Licensing.MachineLicenseClient.FormatIst(row.GetProperty("redeemed_at").GetDateTimeOffset()))).ToArray();
        var audit = System.Text.Json.Nodes.JsonNode.Parse(legacy.GetProperty("audit").GetRawText());
        FormatDatesIst(audit);
        _audit.Text = audit?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "[]";
    }

    private string RequiredReason()
    {
        var reason = _reason.Text.Trim();
        if (reason.Length < 3 || reason.Length > 1000 || reason.Any(char.IsControl)) throw new InvalidOperationException("audit.reason_required");
        return reason;
    }
    private bool ConfirmAction(string action, DeviceRow? row)
    {
        var reason = RequiredReason();
        return MessageBox.Show($"{action}\nPC: {row?.DeviceId ?? "Not device-specific"}\nCurrent plan: {row?.Plan ?? "None"}; status: {row?.Status ?? "N/A"}; revision: {row?.Revision.ToString() ?? "N/A"}\nDuration selection: {_months.SelectedItem} calendar month(s). Renewal extends from later of NOW/expiry. Replacement grant starts NOW; suspension does not pause calendar time.\nExpiry input (used only by expiry edit): {_expiry.Text}\nReason: {reason}\n\nRecovery/rebind is a 15-minute support window, not identity verification. A ban/remove stops subsequent online verification; an existing signed response may remain valid until its verification expiry. Continue?", "Confirm server-audited action", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }
    private static string FormatReview(JsonElement result)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(result.GetRawText()); FormatDatesIst(node);
        return node?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "{}";
    }
    private Task ExportDiagnosticsAsync()
    {
        var ticket = _session.Capture(DateTimeOffset.UtcNow, true);
        var picker = new Microsoft.Win32.SaveFileDialog { Title = "New redacted Owner diagnostics file", FileName = "owner-diagnostics.json", Filter = "JSON (*.json)|*.json" };
        if (picker.ShowDialog() != true) return Task.CompletedTask;
        _session.Check(ticket, DateTimeOffset.UtcNow, true);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { schema = 1, application = "JJ-JEWEL-OWNER", version = typeof(LicenseManagementWindow).Assembly.GetName().Version?.ToString(), runtime = Environment.Version.ToString(), os = Environment.OSVersion.Platform.ToString(), backendHost = Uri.TryCreate(_options.ProjectUrl, UriKind.Absolute, out var endpoint) ? endpoint.Host : "Invalid configuration", lastSuccessfulOwnerReview = _lastRefresh, generatedAt = DateTimeOffset.UtcNow, excludes = "Passwords, paths, keys, identifiers, request bodies, exception details and tokens" }, new JsonSerializerOptions { WriteIndented = true });
        using (var output = new System.IO.FileStream(picker.FileName, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write, System.IO.FileShare.None)) { output.Write(bytes); output.Flush(true); }
        _status.Text = "Redacted environment diagnostics exported. A successful review timestamp is not a live health guarantee.";
        return Task.CompletedTask;
    }
    private Task ExportPageAsync()
    {
        var ticket = _session.Capture(DateTimeOffset.UtcNow, true);
        var rows = (_devices.ItemsSource as IEnumerable<DeviceRow>)?.ToArray() ?? Array.Empty<DeviceRow>();
        if (_lastRefresh is null) throw new InvalidOperationException("review.refresh_required");
        if (MessageBox.Show("Export the displayed page only? Contains private machine/binding IDs and plan status. No keys, hardware hashes or session tokens. Store securely; this is not a complete account backup.", "Private data export", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return Task.CompletedTask;
        var picker = new Microsoft.Win32.SaveFileDialog { Title = "Export to a NEW private JSON file", FileName = "owner-pc-page.json", Filter = "JSON (*.json)|*.json", DefaultExt = ".json" };
        if (picker.ShowDialog() != true) return Task.CompletedTask;
        _session.Check(ticket, DateTimeOffset.UtcNow, true);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { schema = 1, observedAt = _lastRefresh, exportedAt = DateTimeOffset.UtcNow, offset = _pageOffset, matchingTotal = _totalDevices, scope = "Displayed page only; not live sync or proof of entitlement", expirySummary = _expiryReport, devices = rows }, new JsonSerializerOptions { WriteIndented = true });
        using (var output = new System.IO.FileStream(picker.FileName, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write, System.IO.FileShare.None)) { output.Write(bytes); output.Flush(true); }
        _status.Text = "Displayed PC page exported. No secrets, hardware hashes or full audit payloads included.";
        return Task.CompletedTask;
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
        var login = action == "owner-login";
        var ticket = _session.Capture(DateTimeOffset.UtcNow, !login);
        if (login) _loginTicket = ticket;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(_options.ProjectUrl!.TrimEnd('/') + "/"), "functions/v1/license-api"));
        request.Headers.TryAddWithoutValidation("apikey", _options.PublicKey);
        request.Content = JsonContent.Create(new { action, body, ownerToken = ticket.Token });
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ticket.Cancellation);
        _session.Check(ticket, DateTimeOffset.UtcNow, !login);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("server.unavailable");
        using var input = await response.Content.ReadAsStreamAsync(ticket.Cancellation);
        using var data = new System.IO.MemoryStream(); var block = new byte[8192]; int count;
        while ((count = await input.ReadAsync(block.AsMemory(), ticket.Cancellation)) != 0)
        {
            if (data.Length + count > 512 * 1024) throw new InvalidOperationException("server.response_too_large");
            data.Write(block, 0, count);
        }
        _session.Check(ticket, DateTimeOffset.UtcNow, !login);
        using var document = JsonDocument.Parse(data.ToArray(), new JsonDocumentOptions { MaxDepth = 24 });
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
            catch (OperationCanceledException) { if (!_closed) _status.Text = "Request cancelled or session changed. Server outcome may be unknown; unlock and refresh before retrying."; }
            catch (InvalidOperationException exception)
            {
                if (exception.Message == "owner.session_required") Lock();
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
    private sealed record DeviceRow(string DeviceId, string BindingId, string? Plan, string Status, string? ExpiresAt, bool Banned, bool TrialUsed, long Revision, string LastServerChange, DateTimeOffset? ExpiryUtc);
    private sealed record KeyRow(string Id, int Months, bool Disabled, string RedeemedAt);
}
