using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.App.Ui.Settings;

/// <summary>The "Jogos" tab.</summary>
internal sealed class GamesPage : Page
{
    private const int Margin49 = 49;

    private readonly IMonitor _monitor;
    private readonly IGameSettingsStore _settings;
    private readonly Func<Game, bool> _isOnline;
    private readonly List<(Control Control, int Height)> _rows = [];
    private GameSections _sections = new([], [], []);
    private bool _built;

    // Parts of the list, or of the first-use state.
    private Label? _title;
    private Label[] _columns = [];
    private KiwiButton? _add;
    private Control? _symbol;
    private Label? _explanation;

    public GamesPage(Theme theme, IMonitor monitor, IGameSettingsStore settings, Func<Game, bool> isOnline)
        : base(theme)
    {
        _monitor = monitor;
        _settings = settings;
        _isOnline = isOnline;
        Reload();
    }

    /// <summary>Reads the games again and rebuilds the list if something changed.</summary>
    public void Reload()
    {
        var sections = GameSections.From(_settings.GetAll(), _isOnline);
        if (_built && sections.Games.SequenceEqual(_sections.Games) && sections.Online.SequenceEqual(_sections.Online)
            && sections.Ignored.SequenceEqual(_sections.Ignored))
        {
            return;
        }

        _sections = sections;
        Build();
    }

    /// <summary>Asks before measuring an online game, and enables it if the user agrees.</summary>
    public void ConfirmOnline(Game game)
    {
        if (ConfirmDialog.Ask(FindForm()!, Theme, game.Name))
        {
            Change(game, settings => settings with { OnlineEnabled = true });
        }
    }

    private void Change(Game game, Func<GameSettings, GameSettings> change)
    {
        _monitor.Apply(game, change(_settings.Get(game)));
        // Rebuilding disposes the control that raised this, so it waits for its event to finish.
        BeginInvoke(Reload);
    }

    private void Build()
    {
        var focused = FocusedName(this);
        var scroll = -AutoScrollPosition.Y;
        SuspendLayout();
        var old = Items.Cast<Control>().ToArray();
        Items.Clear();
        _rows.Clear();
        _title = _explanation = null;
        _columns = [];
        _symbol = null;

        if (_sections.IsEmpty)
        {
            BuildFirstUse();
        }
        else
        {
            BuildList();
        }

        foreach (var control in old)
        {
            control.Dispose();
        }

        _built = true;
        ResumeLayout(true);
        Rearrange();

        AutoScrollPosition = new Point(0, scroll);
        if (focused is not null)
        {
            Items.Find(focused, searchAllChildren: true).FirstOrDefault()?.Focus();
        }
    }

    private void BuildFirstUse()
    {
        _symbol = new SymbolView(Theme) { AccessibleRole = AccessibleRole.Graphic, AccessibleName = "Kiwi" };
        Items.Add(_symbol);
        _title = AddLabel("Nenhum jogo por aqui ainda", Theme.Title, Theme.Ink, ContentAlignment.MiddleCenter);
        _explanation = AddLabel(
            "Abra um jogo e o Kiwi começa a medir sozinho. Ele aparece\nnesta lista depois da primeira sessão.",
            Theme.Body, Theme.Secondary, ContentAlignment.MiddleCenter);
        AddButton();
    }

    private void BuildList()
    {
        _title = AddLabel("O que o Kiwi mede", Theme.Title, Theme.Ink);
        AddButton();
        _columns =
        [
            AddLabel("Jogo", Theme.Small, Theme.Secondary),
            AddLabel("Meta de FPS", Theme.Small, Theme.Secondary),
            AddLabel("Medir", Theme.Small, Theme.Secondary),
        ];

        AddSection("Jogos", null, 40, _sections.Games, online: false, ignored: false);
        AddSection("Jogos online", "Ficam desligados até você ativar cada um.", 72, _sections.Online, online: true, ignored: false);
        AddSection("Ignorados", null, 56, _sections.Ignored, online: false, ignored: true);
    }

    private void AddButton()
    {
        _add = new KiwiButton(Theme, "Adicionar jogo...") { Name = "add" };
        _add.Click += (_, _) => AddGame();
        Items.Add(_add);
    }

    private void AddSection(string title, string? subtitle, int height, IReadOnlyList<SavedGame> games, bool online, bool ignored)
    {
        if (games.Count == 0)
        {
            return;
        }

        var heading = new SectionRow(Theme, title, subtitle);
        _rows.Add((heading, Theme.Px(height)));
        Items.Add(heading);
        foreach (var game in games)
        {
            var row = ignored ? IgnoredRow(game.Game) : MeasuredRow(game, online);
            _rows.Add((row, Theme.Px(48)));
            Items.Add(row);
        }
    }

    private GameRow MeasuredRow(SavedGame saved, bool online)
    {
        var (game, settings) = saved;
        var on = !online || settings.OnlineEnabled;

        var target = new FpsStepper(Theme, $"meta de FPS de {game.Name}", (int)Math.Round(settings.TargetFps), editable: on)
        {
            Name = "target|" + game.ExecutablePath,
        };
        target.Committed += value => Change(game, current => current with { TargetFps = value });

        var toggle = new KiwiToggle(Theme)
        {
            Name = "toggle|" + game.ExecutablePath,
            AccessibleName = $"Medir {game.Name}",
            Checked = on,
            AutoCheck = false,
        };
        toggle.Click += (_, _) =>
        {
            if (!online)
            {
                Change(game, current => current with { Rule = DetectionRule.Ignore });
            }
            else if (on)
            {
                Change(game, current => current with { OnlineEnabled = false });
            }
            else
            {
                ConfirmOnline(game);
            }
        };

        return new GameRow(Theme, game.Name, target, toggle);
    }

    private GameRow IgnoredRow(Game game)
    {
        var button = new KiwiButton(Theme, "Voltar a medir")
        {
            Name = "toggle|" + game.ExecutablePath,
            AccessibleName = $"Voltar a medir {game.Name}",
        };
        // Include and not Automatic: an app added by hand would otherwise not be found again.
        button.Click += (_, _) => Change(game, current => current with { Rule = DetectionRule.Include });
        return new GameRow(Theme, game.Name, null, button);
    }

    private void AddGame()
    {
        using var dialog = new OpenFileDialog { Title = "Adicionar jogo", Filter = "Programas (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
        {
            return;
        }

        var path = dialog.FileName;
        var product = FileVersionInfo.GetVersionInfo(path).ProductName?.Trim();
        var game = new Game(path, string.IsNullOrEmpty(product) ? Path.GetFileNameWithoutExtension(path) : product);
        // A game already listed keeps the name it has.
        game = _settings.GetAll().FirstOrDefault(saved => saved.Game.Equals(game))?.Game ?? game;
        Change(game, current => current with { Rule = DetectionRule.Include });
    }

    protected override int Arrange(int width, int viewHeight)
    {
        if (_add is null)
        {
            return 0;
        }

        var margin = Theme.Px(Margin49);
        if (_symbol is not null)
        {
            var top = Math.Max(Theme.Px(24), (viewHeight - Theme.Px(212)) / 2 - Theme.Px(16));
            var center = width / 2;
            _symbol.SetBounds(center - Theme.Px(36), top, Theme.Px(72), Theme.Px(72));
            _title!.SetBounds(0, top + Theme.Px(88), width, Theme.Px(30));
            _explanation!.SetBounds(0, top + Theme.Px(124), width, Theme.Px(40));
            _add.Place(center - Theme.Px(69), top + Theme.Px(180), Theme.Px(138));
            return Math.Max(viewHeight, top + Theme.Px(212 + 24));
        }

        if (_columns.Length == 0)
        {
            return 0;
        }

        var right = width - margin;
        Place(_title!, margin, Theme.Px(24), right - margin - Theme.Px(154), Theme.Px(30));
        _add.Place(right - Theme.Px(138), Theme.Px(23), Theme.Px(138));
        Place(_columns[0], margin, Theme.Px(75), Theme.Px(100), Theme.Px(19));
        Place(_columns[1], right - Theme.Px(328), Theme.Px(75), Theme.Px(150), Theme.Px(19));
        Place(_columns[2], right - Theme.Px(128), Theme.Px(75), Theme.Px(100), Theme.Px(19));

        // Rows are wider than the text column by the room the focus ring of a switch needs.
        var y = Theme.Px(99);
        foreach (var (control, height) in _rows)
        {
            control.SetBounds(margin, y, right - margin, height);
            y += height;
        }

        return y + Theme.Px(32);
    }

    protected override void PaintContent(Graphics graphics, int width)
    {
        if (_columns.Length > 0)
        {
            Theme.HorizontalLine(graphics, Theme.Px(Margin49), width - Theme.Px(Margin49), Theme.Px(99));
        }
    }

    private static string? FocusedName(Control control) =>
        control.Controls.Cast<Control>()
            .Where(child => child.ContainsFocus)
            .Select(child => child.Name.Contains('|') || child.Name == "add" ? child.Name : FocusedName(child))
            .FirstOrDefault();

    /// <summary>Heading of a section.</summary>
    private sealed class SectionRow : Control
    {
        private readonly Theme _theme;

        public SectionRow(Theme theme, string title, string? subtitle)
        {
            _theme = theme;
            SetStyle(ControlStyles.ContainerControl | ControlStyles.ResizeRedraw, true);
            var top = theme.Px(subtitle is null ? title == "Jogos" ? 11 : 27 : 21);
            var heading = Label(title, theme.Strong, theme.Ink, top);
            heading.AccessibleRole = AccessibleRole.Grouping;
            if (subtitle is not null)
            {
                Label(subtitle, theme.Small, theme.Secondary, theme.Px(44));
            }
        }

        private Label Label(string text, Font font, Color color, int top)
        {
            var label = new Label
            {
                Text = text,
                Font = font,
                ForeColor = color,
                UseMnemonic = false,
                AutoSize = true,
                Location = new Point(-_theme.Px(3), top),
            };
            Controls.Add(label);
            return label;
        }

        protected override void OnPaint(PaintEventArgs e) => _theme.HorizontalLine(e.Graphics, 0, Width, Height);
    }

    /// <summary>A game: initial, name, target and what turns measuring on or off.</summary>
    private sealed class GameRow : Control
    {
        private readonly Theme _theme;
        private readonly Label _name;
        private readonly Control? _target;
        private readonly Control _action;
        private readonly string _initial;

        public GameRow(Theme theme, string name, Control? target, Control action)
        {
            _theme = theme;
            _target = target;
            _action = action;
            _initial = name.Length > 0 ? System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant() : "";
            SetStyle(ControlStyles.ContainerControl | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
            _name = new Label
            {
                Text = name,
                Font = theme.Body,
                ForeColor = theme.Ink,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
            };
            Controls.Add(_name);
            if (target is not null)
            {
                Controls.Add(target);
            }

            Controls.Add(action);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            _name.SetBounds(_theme.Px(41), _theme.Px(8), Math.Max(0, Width - _theme.Px(41 + 340)), _theme.Px(32));
            _target?.SetBounds(Width - _theme.Px(328), _theme.Px(8), _theme.Px(146), _theme.Px(32));
            if (_action is KiwiButton button)
            {
                button.Place(Width - _theme.Px(128), _theme.Px(8), _theme.Px(126));
            }
            else
            {
                // The switch starts 6px before the column, which is the room for its focus ring.
                _action.SetBounds(Width - _theme.Px(134), _theme.Px(8), _theme.Px(128), _theme.Px(32));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var avatar = new Rectangle(0, _theme.Px(8), _theme.Px(32), _theme.Px(32));
            _theme.Fill(e.Graphics, avatar, 8, _theme.Leaf);
            TextRenderer.DrawText(e.Graphics, _initial, _theme.Strong, avatar, _theme.Secondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            _theme.HorizontalLine(e.Graphics, 0, Width, Height);
        }
    }

    private sealed class SymbolView(Theme theme) : Control
    {
        private Bitmap? _image;

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(theme.Background);
            _image ??= Images.Symbol(Width);
            e.Graphics.DrawImageUnscaled(_image, 0, 0);
        }

        protected override void Dispose(bool disposing)
        {
            _image?.Dispose();
            base.Dispose(disposing);
        }
    }
}
