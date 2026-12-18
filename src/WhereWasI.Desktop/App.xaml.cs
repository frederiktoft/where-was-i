using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WhereWasI.Application;
using WhereWasI.Infrastructure;
using WhereWasI.Presentation;
using WhereWasI.Presentation.About;
using WhereWasI.Presentation.Common;
using WhereWasI.Presentation.Launching;

namespace WhereWasI.Desktop;

/// <summary>
/// WPF entry point and composition root: wires the application, infrastructure and view models into a
/// Generic Host, shows the main window and starts the first scan.
/// </summary>
/// <remarks>
/// The host lives as long as the application: it is built and started in <see cref="OnStartup"/> and
/// stopped and disposed in <see cref="OnExit"/>. The application shuts down when the main window
/// closes (<c>ShutdownMode="OnMainWindowClose"</c> in App.xaml). Unhandled exceptions are shown in a
/// message box instead of terminating the process silently.
/// </remarks>
public partial class App : System.Windows.Application
{
    /// <summary>The Generic Host that owns the service provider; null until startup has built it.</summary>
    private IHost? _host;

    /// <summary>
    /// Installs the global exception handlers, builds and starts the host, shows <see cref="MainWindow"/>
    /// and then initializes <see cref="MainViewModel"/> (loads settings and runs the first scan).
    /// </summary>
    /// <remarks>
    /// <c>async void</c> is required by the override; its exceptions are rethrown on the dispatcher and
    /// surface through <see cref="OnDispatcherUnhandledException"/>. The window is shown before the first
    /// scan so the user sees progress immediately.
    /// </remarks>
    /// <param name="e">Startup arguments, passed on to the host builder.</param>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => ShowError(args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            args.SetObserved();
            Dispatcher.BeginInvoke(() => ShowError(args.Exception));
        };

        var builder = Host.CreateApplicationBuilder(e.Args);
        builder.Services
            .AddApplication()
            .AddInfrastructure()
            .AddSingleton<IFolderPicker, WpfFolderPicker>()
            .AddSingleton<IClipboard, WpfClipboard>()
            .AddSingleton(WpfAboutDialog.ReadInfo())
            .AddSingleton<IAboutDialog, WpfAboutDialog>()
            .AddSingleton(LaunchCommandResolver.ForCurrentProcess())
            .AddSingleton<IFolderLauncher, ProcessFolderLauncher>()
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>();
        _host = builder.Build();
        await _host.StartAsync();

        var window = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
        await _host.Services.GetRequiredService<MainViewModel>().InitializeAsync();
    }

    /// <summary>Stops the host (waiting at most two seconds) and disposes it before the process exits.</summary>
    /// <param name="e">Exit arguments.</param>
    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            _host.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            _host.Dispose();
        }

        base.OnExit(e);
    }

    /// <summary>Shows exceptions thrown on the UI thread and marks them handled, so the application keeps running.</summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        ShowError(e.Exception);
    }

    /// <summary>Shows an error message box for an unexpected exception.</summary>
    /// <param name="exception">The exception, or null when the runtime did not supply one.</param>
    private static void ShowError(Exception? exception) =>
        MessageBox.Show(
            exception?.Message ?? "An unknown error occurred.",
            "Where was I? - Unexpected error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
}
