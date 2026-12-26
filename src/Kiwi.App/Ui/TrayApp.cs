using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Kiwi.App.Ui.Settings;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Ui;

/// <summary>
/// The tray icon, its menu and notifications, and the door to the settings window. Raw Win32 on purpose:
/// WinForms is only loaded when the settings window is opened (docs/design.md, memory budget).
/// </summary>
internal sealed class TrayApp
{
    private const string WindowClassName = "Kiwi.Tray";
    private const string ShowSettingsName = "Kiwi.ShowSettings";
    private const int IconId = 1;
    private const int CallbackMessage = Native.WM_APP + 1;
    private const int RefreshMessage = Native.WM_APP + 2;
    private const nint BalloonTimer = 1;
    private const nint TrimTimer = 2;

    private readonly IMonitor _monitor;
    private readonly IGameSettingsStore _settings;
    private readonly Func<Game, bool> _isOnline;
    private readonly string _reportsFolder;
    private readonly ConcurrentQueue<Notice> _notices = new();
    private readonly Native.WindowProc _proc;

    private nint _window;
    private uint _taskbarCreated;
    private uint _showSettings;
    private nint _icon;
    private nint _balloonIcon;
    private (TrayState State, int Size, bool Light) _iconKey;
    private TrayMenu? _menu;
    private Notice? _shown;
    private bool _balloonBusy;
    private bool _quit;
    private bool _settingsRequested;
    private Game? _confirmRequested;
    private SettingsSession? _open;

    public TrayApp(IMonitor monitor, IGameSettingsStore settings, Func<Game, bool> isOnline, string reportsFolder)
    {
        _monitor = monitor;
        _settings = settings;
        _isOnline = isOnline;
        _reportsFolder = reportsFolder;
        _proc = Handle;
        // From now on, so that nothing said while the session cycle starts is lost.
        _monitor.StateChanged += OnStateChanged;
        _monitor.Notified += Notify;
    }

    /// <summary>Asks the Kiwi that is already running to show its settings. False if none was found.</summary>
    public static bool ShowSettingsOfRunningInstance()
    {
        var window = Native.FindWindowW(WindowClassName, null);
        if (window == 0)
        {
            return false;
        }

        Native.GetWindowThreadProcessId(window, out var process);
        Native.AllowSetForegroundWindow(process);
        return Native.PostMessageW(window, Native.RegisterWindowMessageW(ShowSettingsName), 0, 0);
    }

    /// <summary>A message box, for what keeps Kiwi from starting at all.</summary>
    public static void ShowError(string text) => Native.MessageBoxW(0, text, "Kiwi", 0x30 /* MB_ICONWARNING */);

    /// <summary>Shows a notification. Callable from any thread, also before <see cref="Run"/>.</summary>
    public void Notify(Notice notice)
    {
        _notices.Enqueue(notice);
        Post(RefreshMessage);
    }

    /// <summary>Puts the icon in the tray and handles messages until the user quits. Needs an STA thread.</summary>
    public void Run()
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            throw new InvalidOperationException("TrayApp needs [STAThread].");
        }

        CreateWindow();
        try
        {
            AddIcon();
            Post(RefreshMessage);
            while (!_quit && Native.GetMessageW(out var message, 0, 0, 0) > 0)
            {
                Native.TranslateMessage(ref message);
                Native.DispatchMessageW(ref message);

                // Opened from here, and not from the window procedure, because it only returns when closed.
                if (_settingsRequested && !_quit)
                {
                    _settingsRequested = false;
                    Guard(ShowSettings, "Não foi possível abrir as configurações.");
                }
            }
        }
        finally
        {
            _monitor.StateChanged -= OnStateChanged;
            _monitor.Notified -= Notify;
            var data = IconData(0);
            Native.Shell_NotifyIconW(Native.NIM_DELETE, ref data);
            Native.DestroyWindow(_window);
            _window = 0;
            Native.UnregisterClassW(WindowClassName, Native.GetModuleHandleW(0));
            Native.DestroyIcon(_icon);
            Native.DestroyIcon(_balloonIcon);
            _icon = _balloonIcon = 0;
        }
    }

    private void CreateWindow()
    {
        var windowClass = new Native.WindowClass { Proc = _proc, Instance = Native.GetModuleHandleW(0), ClassName = WindowClassName };
        if (Native.RegisterClassW(ref windowClass) == 0)
        {
            throw new Win32Exception();
        }

        // A hidden top-level window, not a message-only one, to get the broadcasts.
        _window = Native.CreateWindowExW(0, WindowClassName, "Kiwi", 0, 0, 0, 0, 0, 0, 0, windowClass.Instance, 0);
        if (_window == 0)
        {
            throw new Win32Exception();
        }

        _taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
        _showSettings = Native.RegisterWindowMessageW(ShowSettingsName);

        // Kiwi runs elevated and Explorer does not: its messages have to be let through.
        Native.ChangeWindowMessageFilterEx(_window, _taskbarCreated, 1 /* MSGFLT_ALLOW */, 0);
        Native.ChangeWindowMessageFilterEx(_window, CallbackMessage, 1, 0);
    }

    private void OnStateChanged() => Post(RefreshMessage);

    private void Post(int message)
    {
        var window = _window;
        if (window != 0)
        {
            Native.PostMessageW(window, (uint)message, 0, 0);
        }
    }

    private nint Handle(nint window, uint message, nint wParam, nint lParam)
    {
        // An exception must not cross into Windows: it would end the process, and the session with it.
        try
        {
            if (message == _taskbarCreated && message != 0)
            {
                AddIcon();
            }
            else if (message == _showSettings && message != 0)
            {
                RequestSettings(null);
            }
            else
            {
                switch ((int)message)
                {
                    case CallbackMessage:
                        OnIcon((int)(lParam & 0xFFFF), (short)(wParam & 0xFFFF), (short)((wParam >> 16) & 0xFFFF));
                        return 0;
                    case RefreshMessage:
                        UpdateIcon();
                        ShowNextNotice();
                        _open?.Refresh();
                        return 0;
                    case Native.WM_MEASUREITEM when _menu is not null:
                        _menu.Measure(lParam);
                        return 1;
                    case Native.WM_DRAWITEM when _menu is not null:
                        _menu.Draw(lParam);
                        return 1;
                    case Native.WM_ENTERIDLE when _menu is not null && wParam == 2 /* MSGF_MENU */:
                        _menu.Round(lParam);
                        return 0;
                    case Native.WM_TIMER when wParam == BalloonTimer:
                        BalloonDone();
                        return 0;
                    case Native.WM_TIMER when wParam == TrimTimer:
                        Native.KillTimer(window, TrimTimer);
                        TrimMemory();
                        return 0;
                    case Native.WM_SETTINGCHANGE:
                    case Native.WM_DISPLAYCHANGE:
                    case Native.WM_DPICHANGED:
                        UpdateIcon();
                        break;
                    case Native.WM_CLOSE:
                        Quit();
                        return 0;
                }
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError(exception.ToString());
        }

        return Native.DefWindowProcW(window, message, wParam, lParam);
    }

    private void OnIcon(int notification, int x, int y)
    {
        switch (notification)
        {
            case Native.NIN_SELECT:
            case Native.NIN_KEYSELECT:
            case Native.WM_CONTEXTMENU:
                ShowMenu(x, y);
                break;
            case Native.NIN_BALLOONUSERCLICK:
                if (_shown?.ReportPath is { } report)
                {
                    Guard(() => Shell.OpenReport(report, _reportsFolder), "Não foi possível abrir o relatório.");
                }

                BalloonDone();
                break;
            case Native.NIN_BALLOONTIMEOUT:
            case Native.NIN_BALLOONHIDE:
                BalloonDone();
                break;
        }
    }

    private void ShowMenu(int x, int y)
    {
        if (_menu is not null)
        {
            return;
        }

        var state = _monitor.State;
        var report = _monitor.LastReportPath;
        var monitor = Native.MonitorFromPoint(new Native.Point { X = x, Y = y }, 2 /* nearest */);
        var dpi = Native.GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 ? dpiX : 96;

        MenuCommand command;
        using (_menu = new TrayMenu(TrayText.Menu(state, report is not null), dpi))
        {
            command = _menu.Show(_window, x, y);
        }

        _menu = null;
        Guard(() => Execute(command, state, report), "Não foi possível concluir a ação.");
    }

    private void Execute(MenuCommand command, MonitorState state, string? report)
    {
        switch (command)
        {
            case MenuCommand.MonitorCurrentApp:
                _monitor.MonitorForegroundApp();
                break;
            case MenuCommand.IgnoreGame when TrayText.GameOf(state) is { } game:
                _monitor.Apply(game, _settings.Get(game) with { Rule = DetectionRule.Ignore });
                break;
            case MenuCommand.EnableOnlineGame when TrayText.GameOf(state) is { } game:
                RequestSettings(game);
                break;
            case MenuCommand.OpenLastReport when report is not null:
                Shell.OpenReport(report, _reportsFolder);
                break;
            case MenuCommand.Settings:
                RequestSettings(null);
                break;
            case MenuCommand.Quit:
                Quit();
                break;
        }
    }

    private void RequestSettings(Game? confirm)
    {
        if (_open is not null)
        {
            _open.Activate(confirm);
            return;
        }

        _settingsRequested = true;
        _confirmRequested = confirm;
        Native.PostMessageW(_window, Native.WM_NULL, 0, 0);
    }

    // Kept out of Run so that the WinForms assemblies are only loaded when this is first called.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ShowSettings()
    {
        Native.KillTimer(_window, TrimTimer);
        _open = new SettingsSession(_monitor, _settings, _isOnline, _reportsFolder);
        try
        {
            _open.Run(_confirmRequested);
        }
        finally
        {
            _open = null;
            // A moment later, when the window is gone for good.
            Native.SetTimer(_window, TrimTimer, 1000, 0);
        }
    }

    private void Quit()
    {
        _quit = true;
        _open?.Close();
        if (_menu is not null)
        {
            Native.EndMenu();
        }

        Native.PostMessageW(_window, Native.WM_NULL, 0, 0);
    }

    // Measured: the settings window leaves memory behind that the tray never touches again.
    private static void TrimMemory()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), -1, -1);
    }

    private Native.NotifyIconData IconData(int flags) => new()
    {
        Size = Marshal.SizeOf<Native.NotifyIconData>(),
        Window = _window,
        Id = IconId,
        Flags = flags,
        CallbackMessage = CallbackMessage,
        Icon = _icon,
        Tip = "",
        Info = "",
        InfoTitle = "",
    };

    private void AddIcon()
    {
        _iconKey = default;
        LoadIcon(out var tip);
        var data = IconData(Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
        data.Tip = tip;
        // Fails while the taskbar is not there yet; TaskbarCreated brings us back.
        Native.Shell_NotifyIconW(Native.NIM_ADD, ref data);
        data.Version = 4;
        Native.Shell_NotifyIconW(Native.NIM_SETVERSION, ref data);
    }

    private void UpdateIcon()
    {
        LoadIcon(out var tip);
        var data = IconData(Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
        data.Tip = tip;
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);
    }

    private void LoadIcon(out string tip)
    {
        var state = _monitor.State;
        tip = Truncate(TrayText.Tooltip(state), 127);

        var taskbar = Native.FindWindowW("Shell_TrayWnd", null);
        var dpi = Native.GetDpiForWindow(taskbar != 0 ? taskbar : _window);
        var size = Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi);
        var key = (TrayText.IconOf(state), size, SystemTheme.TaskbarIsLight);
        if (key != _iconKey || _icon == 0)
        {
            var old = _icon;
            _icon = Native.CreateIcon(KiwiArt.Tray(key.Item1, key.size, key.TaskbarIsLight), size);
            _iconKey = key;
            Native.DestroyIcon(old);
        }
    }

    // Windows does not say which notification was clicked, so there is only one on screen at a time: the
    // next waits for this one to be clicked, dismissed or to time out.
    private void ShowNextNotice()
    {
        if (_balloonBusy || !_notices.TryDequeue(out var notice))
        {
            return;
        }

        if (_balloonIcon == 0)
        {
            var size = Native.GetSystemMetricsForDpi(Native.SM_CXICON, Native.GetDpiForWindow(_window));
            _balloonIcon = Native.CreateIcon(KiwiArt.Symbol(size), size);
        }

        _shown = notice;
        _balloonBusy = true;
        var data = IconData(Native.NIF_INFO | Native.NIF_SHOWTIP);
        data.InfoTitle = Truncate(notice.Title, 63);
        data.Info = Truncate(notice.Text, 255);
        // Silent: a notice may arrive in the middle of a game.
        data.InfoFlags = Native.NIIF_USER | Native.NIIF_LARGE_ICON | Native.NIIF_NOSOUND | Native.NIIF_RESPECT_QUIET_TIME;
        data.BalloonIcon = _balloonIcon;
        Native.Shell_NotifyIconW(Native.NIM_MODIFY, ref data);

        // In case Windows never says the notification is gone.
        Native.SetTimer(_window, BalloonTimer, 30_000, 0);
    }

    // _shown stays: a later click in the notification center opens the last report that was announced.
    private void BalloonDone()
    {
        Native.KillTimer(_window, BalloonTimer);
        _balloonBusy = false;
        ShowNextNotice();
    }

    private void Guard(Action action, string failure)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceError(exception.ToString());
            Notify(new Notice("Algo deu errado", failure));
        }
    }

    private static string Truncate(string text, int length) =>
        text.Length <= length ? text : text[..(length - 1)] + "…";
}
