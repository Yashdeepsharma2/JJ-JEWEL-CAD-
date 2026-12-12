using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using JJ.JewelCad.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace JJ.JewelCad.Owner;

public partial class App : System.Windows.Application
{
    private IHost? _host;
    private JJ.JewelCad.Diagnostics.ProcessFailureCapture? _failures;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _failures = new JJ.JewelCad.Diagnostics.ProcessFailureCapture("Owner");
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        try
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (!JJ.JewelCad.Presentation.StartupConfiguration.EnsureConfigured("JJ-JEWEL-OWNER"))
            {
                Shutdown();
                return;
            }
            var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ??
                (Debugger.IsAttached ? "Development" : "Production");
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                Args = e.Args,
                ApplicationName = "JJ-JEWEL-OWNER",
                ContentRootPath = AppContext.BaseDirectory,
                EnvironmentName = environment
            });
            builder.Services.AddJewelCadOwnerApplication(builder.Configuration, builder.Environment.EnvironmentName);
            builder.Services.AddSingleton<LicenseManagementWindow>();
            _host = builder.Build();
            await _host.StartAsync();
            var window = _host.Services.GetRequiredService<LicenseManagementWindow>();
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();
        }
        catch (Exception exception)
        {
            _failures?.Record("startup-failed", exception);
            MessageBox.Show(JJ.JewelCad.Presentation.StartupConfiguration.DescribeFailure("JJ-JEWEL-OWNER", exception), "Startup error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            try { await _host.StopAsync(TimeSpan.FromSeconds(5)); }
            catch { /* Shutdown remains best-effort; the application can still close. */ }
            _host.Dispose();
        }
        _failures?.Dispose();
        base.OnExit(e);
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
