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
        _services = UpdaterServices.Build();
        MainWindow = new MainWindow(ActivatorUtilities.CreateInstance<MainViewModel>(_services));
        MainWindow.Show();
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
