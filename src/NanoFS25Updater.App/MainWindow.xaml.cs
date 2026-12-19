using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace NanoFS25Updater.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private Forms.NotifyIcon? _tray;
    private System.Drawing.Icon? _icon;
    private bool _exit;
    private bool _waitingToClose;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _vm = viewModel;
        _vm.NoteStartup("DataContext assigned.");
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        if (Width < 850) _vm.SidebarExpanded = false;
        Loaded += async (_, _) =>
        {
            _vm.NoteStartup("Main window loaded.");
            await _vm.InitializeAsync();
        };
        ContentRendered += (_, _) => VerifyShellRendered();
        _vm.TrayChanged += ApplyTray;
        _vm.Notify += (title, message) => _tray?.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Info);
        _vm.ExitRequested += () => { _exit = true; Close(); };
        AddHandler(PasswordBox.PasswordChangedEvent, new RoutedEventHandler((_, args) =>
        {
            if (args.OriginalSource is PasswordBox box)
            {
                if (box.Name == "DiscordWebhookBox") _vm.EnteredWebhook = box.Password;
                else
                {
                    _vm.EnteredCode = box.Password;
                    _vm.NoteFeedCodeEdited();
                }
            }
        }));
    }

    private void VerifyShellRendered()
    {
        // Native chrome can appear while the WPF client area fails to compose.
        // Log a clear milestone so Activity/logs diagnose black-screen regressions.
        bool hasContent = Content is FrameworkElement root
            && root.IsVisible
            && root.ActualWidth > 0
            && root.ActualHeight > 0;
        _vm.NoteStartup(hasContent
            ? "Main window content rendered."
            : "Main window content missing or zero-sized after ContentRendered.");
        if (!hasContent) _vm.ReportShellRenderFailure();
    }

    private void ApplyTray()
    {
        if (!_vm.TrayEnabled) { DisposeTray(); return; }
        if (_tray is not null) return;
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/updater.ico"));
        if (resource?.Stream is null) { DisposeTray(); return; }
        using var stream = resource.Stream;
        using var source = new System.Drawing.Icon(stream);
        _icon = (System.Drawing.Icon)source.Clone();
        _tray = new Forms.NotifyIcon { Icon = _icon, Text = "Nano's FS25 Updater", Visible = true };
        var menu = new Forms.ContextMenuStrip();
        void Item(string name, Action action) => menu.Items.Add(name, null, (_, _) => Dispatcher.Invoke(action));
        Item("Open Updater", Reveal);
        Item("Check Server Status", () => { Reveal(); _vm.CheckServerCommand.Execute(null); });
        Item("Check for Mod Updates", () => { Reveal(); _vm.CheckCommand.Execute(null); });
        Item("Synchronize Mods", () => { Reveal(); _vm.SyncCommand.Execute(null); });
        Item("Join Server", () => { Reveal(); _vm.LaunchCommand.Execute(null); });
        Item("Pause Downloads", () => _vm.PauseCommand.Execute(null));
        Item("Settings", () => { Reveal(); _vm.NavigateCommand.Execute("Settings"); });
        Item("Exit", () => { _exit = true; Close(); });
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => Dispatcher.Invoke(Reveal);
    }

    private void DisposeTray()
    {
        _tray?.ContextMenuStrip?.Dispose();
        _tray?.Dispose();
        _tray = null;
        _icon?.Dispose();
        _icon = null;
    }

    private void Reveal() { Show(); WindowState = WindowState.Normal; Activate(); }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && _vm?.CanHide == true) Hide();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exit && _vm.CanHide) { e.Cancel = true; Hide(); return; }
        if (!_exit && !_vm.ConfirmLeaveSettings()) { e.Cancel = true; return; }
        if (_vm.Busy)
        {
            e.Cancel = true;
            if (!_waitingToClose)
            {
                _waitingToClose = true;
                _ = CloseAfterWorkAsync();
            }
            return;
        }
        _vm.Stop();
        DisposeTray();
        base.OnClosing(e);
    }

    private async System.Threading.Tasks.Task CloseAfterWorkAsync()
    {
        _exit = true;
        await _vm.WaitForIdleAsync();
        Close();
    }
}
