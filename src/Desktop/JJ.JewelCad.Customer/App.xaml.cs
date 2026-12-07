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
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        try
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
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
            builder.Services.AddSingleton<CustomerMainViewModel>();
            builder.Services.AddSingleton<MainWindow>();
            _host = builder.Build();
            await _host.StartAsync();
            var window = _host.Services.GetRequiredService<MainWindow>();
            await window.RestoreWindowPlacementAsync(CancellationToken.None);
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();
        }
        catch (Exception exception)
        {
            MessageBox.Show(JJ.JewelCad.Presentation.StartupConfiguration.DescribeFailure("JJ-JEWEL-CAD", exception), "Startup error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        if (_host is not null)
        {
            try { await _host.StopAsync(TimeSpan.FromSeconds(5)); }
            catch { /* Shutdown remains best-effort; the application can still close. */ }
            _host.Dispose();
        }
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
        e.Handled = true;
        MessageBox.Show("An unexpected error occurred. The application will remain open if possible; check redacted diagnostics.",
            "Unexpected error", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
