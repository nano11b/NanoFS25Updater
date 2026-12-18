using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using NanoFS25Updater.Infrastructure;

namespace NanoFS25Updater.App;

public partial class App : Application
{
    private Mutex? _instance;
    private ServiceProvider? _services;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        _instance = new Mutex(true, @"Local\SevenLabs.NanoFS25Updater", out var first);
        if (!first)
        {
            MessageBox.Show("The updater is already open. Check the Windows notification area.", "Nano's FS25 Updater");
            Shutdown();
            return;
        }
        try
        {
            _services = UpdaterServices.Build();
            var log = _services.GetRequiredService<ActivityLog>();
            log.Write("startup", "Application startup.");
            log.Write("startup", "Dependency injection initialized.");
            var viewModel = ActivatorUtilities.CreateInstance<MainViewModel>(_services);
            log.Write("startup", "Main view model created.");
            MainWindow = new MainWindow(viewModel);
            log.Write("startup", "Main window created.");
            MainWindow.Show();
            log.Write("startup", "Main window shown.");
        }
        catch (Exception error)
        {
            try
            {
                MessageBox.Show(
                    "The updater could not start.\n\n" + SanitizeStartupError(error),
                    "Nano's FS25 Updater");
            }
            catch { /* last resort */ }
            Shutdown(-1);
        }
    }

    private static string SanitizeStartupError(Exception error)
    {
        var text = error.GetBaseException().Message ?? "Unknown error.";
        if (text.Length > 400) text = text[..400] + "…";
        return text;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        ReportUnhandled(e.Exception);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        ReportUnhandled(e.Exception.GetBaseException());
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex) ReportUnhandled(ex);
    }

    private static void ReportUnhandled(Exception error)
    {
        try
        {
            if (Current?.MainWindow?.DataContext is MainViewModel vm)
                vm.ReportUnhandled(error);
            else
                MessageBox.Show("An unexpected error occurred. Check Activity for details.", "Nano's FS25 Updater");
        }
        catch
        {
            try { MessageBox.Show("An unexpected error occurred.", "Nano's FS25 Updater"); }
            catch { /* last resort: keep the process alive */ }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
