using System.Drawing;
using System.Windows.Forms;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Ui.Settings;

/// <summary>One opening of the settings window. All calls come from the tray's thread.</summary>
internal sealed class SettingsSession(IMonitor monitor, IGameSettingsStore settings, Func<Game, bool> isOnline, string reportsFolder)
{
    private static bool s_initialized;
    private SettingsForm? _form;

    /// <summary>Shows the window and returns when it is closed.</summary>
    /// <param name="confirm">An online game to ask about right away.</param>
    public void Run(Game? confirm)
    {
        if (!s_initialized)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            s_initialized = true;
        }

        using var form = new SettingsForm(monitor, settings, isOnline, reportsFolder);
        _form = form;
        form.Shown += (_, _) =>
        {
            Native.SetForegroundWindow(form.Handle);
            if (confirm is not null)
            {
                form.BeginInvoke(() => form.Confirm(confirm));
            }
        };
        Application.Run(form);
        _form = null;
    }

    /// <summary>Brings the open window to the front.</summary>
    public void Activate(Game? confirm)
    {
        if (_form is not { IsHandleCreated: true } form)
        {
            return;
        }

        if (form.WindowState == FormWindowState.Minimized)
        {
            form.WindowState = FormWindowState.Normal;
        }

        form.Activate();
        Native.SetForegroundWindow(form.Handle);
        // Not while a dialog is already open: the form is disabled then.
        if (confirm is not null && form.CanFocus)
        {
            form.BeginInvoke(() => form.Confirm(confirm));
        }
    }

    public void Refresh()
    {
        if (_form is { IsHandleCreated: true } form)
        {
            form.BeginInvoke(form.Reload);
        }
    }

    // Also closes the dialogs that may be open on top of the window.
    public void Close() => Application.ExitThread();
}

internal sealed class SettingsForm : Form
{
    private readonly IMonitor _monitor;
    private readonly IGameSettingsStore _settings;
    private readonly Func<Game, bool> _isOnline;
    private readonly string _reportsFolder;
    private readonly Icon _icon;
    private Theme? _theme;
    private GamesPage? _games;
    private GeneralPage? _general;
    private bool _generalSelected;

    public SettingsForm(IMonitor monitor, IGameSettingsStore settings, Func<Game, bool> isOnline, string reportsFolder)
    {
        _monitor = monitor;
        _settings = settings;
        _isOnline = isOnline;
        _reportsFolder = reportsFolder;

        using (var stream = new MemoryStream())
        {
            KiwiArt.WriteAppIcon(stream, largest: 48);
            stream.Position = 0;
            _icon = new Icon(stream);
        }

        Text = "Configurações do Kiwi";
        Icon = _icon;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        CreateHandle();

        // Centered on the screen in use, at the size of the design or what fits.
        var screen = Screen.FromPoint(Cursor.Position);
        Location = screen.WorkingArea.Location;
        var scale = DeviceDpi / 96.0;
        var area = screen.WorkingArea;
        var frame = Size - ClientSize;
        ClientSize = new Size(
            Math.Min((int)(960 * scale), area.Width - frame.Width),
            Math.Min((int)(682 * scale), area.Height - frame.Height));
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        Build();
    }

    public void Reload()
    {
        if (!IsDisposed)
        {
            _games?.Reload();
        }
    }

    public void Confirm(Game game)
    {
        Select(general: false);
        _games!.ConfirmOnline(game);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!SystemInformation.HighContrast)
        {
            const int captionColor = 35;
            var white = 0xFFFFFF;
            Native.DwmSetWindowAttribute(Handle, captionColor, ref white, sizeof(int));
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Reload();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Build();
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        Build();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is (Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab))
        {
            Select(!_generalSelected);
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _theme?.Dispose();
            _icon.Dispose();
        }
    }

    private void Select(bool general)
    {
        var tabs = Controls.OfType<TabStrip>().Single();
        (general ? tabs.General : tabs.Games).Checked = true;
    }

    private void Build()
    {
        SuspendLayout();
        var old = Controls.Cast<Control>().ToArray();
        Controls.Clear();
        foreach (var control in old)
        {
            control.Dispose();
        }

        _theme?.Dispose();
        var theme = _theme = new Theme(DeviceDpi);
        BackColor = theme.Background;
        MinimumSize = SizeFromClientSize(new Size(theme.Px(720), theme.Px(420)));

        _games = new GamesPage(theme, _monitor, _settings, _isOnline) { Visible = !_generalSelected };
        _general = new GeneralPage(theme, _settings, _reportsFolder) { Visible = _generalSelected };
        var tabs = new TabStrip(theme);
        (_generalSelected ? tabs.General : tabs.Games).Checked = true;
        tabs.General.CheckedChanged += (_, _) =>
        {
            _generalSelected = tabs.General.Checked;
            _games.Visible = !_generalSelected;
            _general.Visible = _generalSelected;
        };

        // The docked strip is added last to take its place first.
        tabs.TabIndex = 0;
        _games.TabIndex = 1;
        _general.TabIndex = 2;
        Controls.Add(_games);
        Controls.Add(_general);
        Controls.Add(tabs);
        ResumeLayout(true);
        ActiveControl = tabs;
    }

    private sealed class TabStrip : Panel
    {
        private readonly Theme _theme;

        public TabStrip(Theme theme)
        {
            _theme = theme;
            Dock = DockStyle.Top;
            Height = theme.Px(45);
            BackColor = theme.Background;
            AccessibleRole = AccessibleRole.PageTabList;
            Games = new KiwiTab(theme, "Jogos");
            General = new KiwiTab(theme, "Geral");
            var x = theme.Px(49);
            foreach (var tab in new[] { Games, General })
            {
                tab.SetBounds(x, 0, tab.TextWidth + theme.Px(4), theme.Px(44));
                x = tab.Right + theme.Px(20);
                Controls.Add(tab);
            }
        }

        public KiwiTab Games { get; }

        public KiwiTab General { get; }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            _theme.HorizontalLine(e.Graphics, 0, Width, Height);
        }
    }
}
