using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using JJ.JewelCad.Application.Abstractions;
using JJ.JewelCad.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace JJ.JewelCad.Customer;

public partial class App : System.Windows.Application
{
    private IHost? _host;
    private JJ.JewelCad.Diagnostics.ProcessFailureCapture? _failures;
    private JJ.JewelCad.Presentation.SingleInstanceLease? _instanceLease;
    private LicenseAccessWindow? _planWindow;
    private System.Windows.Threading.DispatcherTimer? _licenseTimer;
    private readonly CancellationTokenSource _licenseLifetime = new();
    private string _themePreference = "System";

    public void ApplyTheme(string preference)
    {
        _themePreference = preference is "Dark" or "Light" ? preference : "System";
        var resourceName = SystemParameters.HighContrast
            ? "HighContrast"
            : _themePreference switch
            {
                "Dark" => "Dark",
                "Light" => "Light",
                _ => IsSystemLightTheme() ? "Light" : "Dark"
            };

        var dictionaries = Resources.MergedDictionaries;
        for (var index = dictionaries.Count - 1; index >= 0; index--)
        {
            if (dictionaries[index].Contains("AppBackgroundBrush")) dictionaries.RemoveAt(index);
        }

        dictionaries.Insert(0, new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/JJ-JEWEL-CAD;component/Themes/{resourceName}.xaml", UriKind.Absolute)
        });
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _failures = new JJ.JewelCad.Diagnostics.ProcessFailureCapture("Customer");
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        try
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var userDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(userDirectory)) throw new InvalidOperationException("The per-user application directory is unavailable.");
            _instanceLease = JJ.JewelCad.Presentation.SingleInstanceLease.TryAcquire(
                System.IO.Path.Combine(userDirectory, "JJ-JEWEL-CAD", "customer.instance"));
            if (_instanceLease is null)
            {
                MessageBox.Show("JJ-JEWEL-CAD is already running, or its process lease is unavailable. Use the existing workspace; no second Rhino session was started.",
                    "JJ-JEWEL-CAD", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            if (!JJ.JewelCad.Presentation.StartupConfiguration.EnsureConfigured("JJ-JEWEL-CAD"))
            {
                Shutdown();
                return;
            }
            var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ??
                (Debugger.IsAttached ? "Development" : "Production");
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                Args = e.Args,
                ApplicationName = "JJ-JEWEL-CAD",
                ContentRootPath = AppContext.BaseDirectory,
                EnvironmentName = environment
            });
            builder.Services.AddJewelCadCustomerApplication(builder.Configuration, builder.Environment.EnvironmentName);
            builder.Services.AddSingleton<IUserInteractionService, WpfUserInteractionService>();
            builder.Services.AddSingleton<ITextAttachmentPicker, WpfTextAttachmentPicker>();
            builder.Services.AddSingleton<IComponentLibraryFilePicker, WpfComponentLibraryFilePicker>();
            builder.Services.AddSingleton<IWindowPlacementStore, JsonWindowPlacementStore>();
            builder.Services.AddSingleton<JJ.JewelCad.Licensing.MachineLicenseClient>();
            builder.Services.AddSingleton<CustomerMainViewModel>();
            builder.Services.AddSingleton<MainWindow>();
            _host = builder.Build();
            await _host.StartAsync();
            var window = _host.Services.GetRequiredService<MainWindow>();
            await window.RestoreWindowPlacementAsync(CancellationToken.None);
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();
            _licenseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            var checking = false;
            var refreshClock = Stopwatch.StartNew();
            var nextRefresh = TimeSpan.Zero;
            _licenseTimer.Tick += async (_, _) =>
            {
                var machine = _host.Services.GetRequiredService<JJ.JewelCad.Licensing.MachineLicenseClient>();
                var viewModel = _host.Services.GetRequiredService<CustomerMainViewModel>();
                viewModel.UpdateLicenseState();
                if (checking || machine.IsChecking || refreshClock.Elapsed < nextRefresh ||
                    e.Args.Contains("--startup-smoke", StringComparer.Ordinal)) return;
                checking = true;
                nextRefresh = refreshClock.Elapsed + TimeSpan.FromSeconds(15);
                try { await machine.RequestAsync("license-status", null, _licenseLifetime.Token); }
                catch { /* Workspace remains open; licensed commands remain unavailable. */ }
                finally { checking = false; viewModel.UpdateLicenseState(); }
            };
            _licenseTimer.Start();
        }
        catch (Exception exception)
        {
            _failures?.Record("startup-failed", exception);
            MessageBox.Show(JJ.JewelCad.Presentation.StartupConfiguration.DescribeFailure("JJ-JEWEL-CAD", exception), "Startup error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    public void ShowMachinePlan()
    {
        if (_host is null) return;
        if (_planWindow is not null) { _planWindow.Activate(); return; }
        _planWindow = ActivatorUtilities.CreateInstance<LicenseAccessWindow>(_host.Services);
        _planWindow.Owner = MainWindow;
        _planWindow.AccessVerified += (_, _) =>
            _host.Services.GetRequiredService<CustomerMainViewModel>().UpdateLicenseState();
        _planWindow.Closed += (_, _) => _planWindow = null;
        _planWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        _licenseTimer?.Stop(); _licenseLifetime.Cancel();
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        if (_host is not null)
        {
            try { await _host.StopAsync(TimeSpan.FromSeconds(5)); }
            catch { /* Shutdown remains best-effort; the application can still close. */ }
            _host.Dispose();
        }
        _instanceLease?.Dispose();
        _failures?.Dispose();
        base.OnExit(e);
    }

    private void OnSystemParametersChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (Dispatcher.HasShutdownStarted) return;
        _ = Dispatcher.BeginInvoke(() => ApplyTheme(_themePreference), DispatcherPriority.ApplicationIdle);
    }

    private static bool IsSystemLightTheme()
    {
        try
        {
            var value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                1);
            return value is not int lightTheme || lightTheme != 0;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException or PlatformNotSupportedException)
        {
            return true;
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _failures?.Record("ui-unhandled", e.Exception);
        e.Handled = true;
        MessageBox.Show("An unexpected UI error occurred. The application will close rather than continue an uncertain operation. Unsaved edits may be lost. Reopen your last saved design; interrupted AI/CAD actions are not replayed automatically.",
            "Unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(-1);
    }
}
