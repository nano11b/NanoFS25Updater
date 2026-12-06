using System.Threading;
using System.Windows;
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

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
