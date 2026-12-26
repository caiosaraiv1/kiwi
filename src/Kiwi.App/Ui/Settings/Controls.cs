using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kiwi.App.Ui.Settings;

// The controls of the design. Each derives from the standard control with the same behavior, to keep its
// keyboard handling and what screen readers say about it, and only repaints it.

/// <summary>A button. The control is 2px larger on each side than the drawn button, for the focus ring.</summary>
internal sealed class KiwiButton : Button
{
    private readonly Theme _theme;
    private readonly bool _primary;

    public KiwiButton(Theme theme, string text, bool primary = false)
    {
        _theme = theme;
        _primary = primary;
        Text = text;
        Font = primary ? theme.Strong : theme.Body;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    /// <summary>Places the drawn button, not counting the room for the focus ring.</summary>
    public void Place(int x, int y, int width) =>
        SetBounds(x - _theme.Px(2), y - _theme.Px(2), width + _theme.Px(4), _theme.Px(36));

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? _theme.Background);
        var bounds = Rectangle.Inflate(ClientRectangle, -_theme.Px(2), -_theme.Px(2));
        _theme.Fill(e.Graphics, bounds, 10, _primary ? _theme.Accent : _theme.Background);
        if (!_primary)
        {
            _theme.Stroke(e.Graphics, bounds, 10, _theme.Line);
        }

        if (Focused && ShowFocusCues)
        {
            _theme.Stroke(e.Graphics, ClientRectangle, 11, _theme.Ink, 2);
        }

        TextRenderer.DrawText(e.Graphics, Text, Font, bounds, _primary ? _theme.OnAccent : _theme.Ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A tab of the window.</summary>
internal sealed class KiwiTab : RadioButton
{
    private readonly Theme _theme;

    public KiwiTab(Theme theme, string text)
    {
        _theme = theme;
        Text = text;
        AccessibleRole = AccessibleRole.PageTab;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    public int TextWidth =>
        TextRenderer.MeasureText(Text, _theme.Strong, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(_theme.Background);
        var text = new Rectangle(0, _theme.Px(12), Width, _theme.Px(20));
        TextRenderer.DrawText(e.Graphics, Text, Checked ? _theme.Strong : _theme.Body, text, Checked ? _theme.Ink : _theme.Secondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (Checked)
        {
            using var brush = new SolidBrush(_theme.Accent);
            e.Graphics.FillRectangle(brush, 0, Height - _theme.Px(2), Width, _theme.Px(2));
        }

        if (Focused && ShowFocusCues)
        {
            _theme.Stroke(e.Graphics, new Rectangle(0, _theme.Px(8), Width, _theme.Px(28)), 4, _theme.Ink, 2);
        }
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        Invalidate();
    }
}

/// <summary>A switch with its state written beside it, 128x32 including the room for the focus ring.</summary>
internal sealed class KiwiToggle : CheckBox
{
    private readonly Theme _theme;

    public KiwiToggle(Theme theme)
    {
        _theme = theme;
        Size = new Size(theme.Px(128), theme.Px(32));
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    // With AutoCheck off, the standard object would not run the Click that changes the setting.
    protected override AccessibleObject CreateAccessibilityInstance() => new Accessible(this);

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.Clear(Parent?.BackColor ?? _theme.Background);
        var track = new Rectangle(_theme.Px(6), _theme.Px(6), _theme.Px(40), _theme.Px(20));
        var knob = _theme.Px(12);
        if (Checked)
        {
            _theme.Fill(graphics, track, 10, _theme.Accent);
        }
        else
        {
            _theme.Stroke(graphics, track, 10, _theme.Secondary);
        }

        using (var brush = new SolidBrush(Checked ? _theme.OnAccent : _theme.Secondary))
        {
            var x = Checked ? track.Right - _theme.Px(4) - knob : track.X + _theme.Px(4);
            graphics.FillEllipse(brush, x, track.Y + _theme.Px(4), knob, knob);
        }

        TextRenderer.DrawText(graphics, Checked ? "Ligado" : "Desligado", _theme.Body,
            new Rectangle(track.Right + _theme.Px(8), 0, Width - track.Right - _theme.Px(8), Height), _theme.Ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues)
        {
            _theme.Stroke(graphics, ClientRectangle, 8, _theme.Ink, 2);
        }
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        Invalidate();
    }

    private sealed class Accessible(KiwiToggle toggle) : CheckBoxAccessibleObject(toggle)
    {
        public override void DoDefaultAction() => toggle.OnClick(EventArgs.Empty);
    }
}

/// <summary>The FPS target: minus, a number that can be typed, and plus. Held buttons repeat.</summary>
internal sealed class FpsStepper : Control
{
    private readonly Theme _theme;
    private readonly TextBox _text;
    private readonly StepButton _less;
    private readonly StepButton _more;
    private int _value;
    private int _committed;

    /// <param name="subject">What the target is of, for screen readers.</param>
    public FpsStepper(Theme theme, string subject, int value, bool editable)
    {
        _theme = theme;
        _value = _committed = value;
        Size = new Size(theme.Px(146), theme.Px(32));
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

        var fill = editable ? theme.Background : theme.Leaf;
        var ink = editable ? theme.Ink : theme.Disabled;
        BackColor = fill;
        _less = new StepButton(theme, plus: false) { AccessibleName = $"Diminuir {subject}", Enabled = editable };
        _more = new StepButton(theme, plus: true) { AccessibleName = $"Aumentar {subject}", Enabled = editable };
        _text = new TextBox
        {
            AccessibleName = char.ToUpperInvariant(subject[0]) + subject[1..],
            BorderStyle = BorderStyle.None,
            TextAlign = HorizontalAlignment.Center,
            Font = theme.Body,
            BackColor = fill,
            ForeColor = ink,
            ReadOnly = !editable,
            TabStop = editable,
            MaxLength = 7,
        };

        Show(value);
        Controls.AddRange([_less, _text, _more]);
        _less.SetBounds(theme.Px(1), theme.Px(1), theme.Px(33), theme.Px(30));
        _more.SetBounds(theme.Px(113), theme.Px(1), theme.Px(32), theme.Px(30));
        _text.SetBounds(theme.Px(36), (Height - _text.PreferredHeight) / 2, theme.Px(75), _text.PreferredHeight);

        _less.Step += () => Set(FpsTarget.Down(_value));
        _more.Step += () => Set(FpsTarget.Up(_value));
        _less.Done += Commit;
        _more.Done += Commit;
        _text.Enter += (_, _) => _text.SelectAll();
        _text.Leave += (_, _) => Accept();
        _text.KeyDown += OnTextKeyDown;
        _text.KeyUp += (_, e) =>
        {
            if (e.KeyCode is Keys.Up or Keys.Down)
            {
                Commit();
            }
        };
    }

    public event Action<int>? Committed;

    protected override void OnPaint(PaintEventArgs e) => PaintFrame(e.Graphics);

    // Also painted by the buttons, which cover the ends of the frame.
    private void PaintFrame(Graphics graphics)
    {
        graphics.Clear(Parent?.BackColor ?? _theme.Background);
        _theme.Fill(graphics, ClientRectangle, 10, BackColor);
        _theme.Stroke(graphics, ClientRectangle, 10, _theme.Line);
        graphics.SmoothingMode = SmoothingMode.None;
        using var brush = new SolidBrush(_theme.Line);
        graphics.FillRectangle(brush, _theme.Px(34), 0, _theme.Px(1), Height);
        graphics.FillRectangle(brush, _theme.Px(112), 0, _theme.Px(1), Height);
    }

    private void OnTextKeyDown(object? sender, KeyEventArgs e)
    {
        if (_text.ReadOnly)
        {
            return;
        }

        switch (e.KeyCode)
        {
            case Keys.Up:
                Set(FpsTarget.Up(FpsTarget.Parse(_text.Text) ?? _value));
                break;
            case Keys.Down:
                Set(FpsTarget.Down(FpsTarget.Parse(_text.Text) ?? _value));
                break;
            case Keys.Enter:
                Accept();
                _text.SelectAll();
                break;
            case Keys.Escape:
                Show(_value);
                break;
            default:
                return;
        }

        e.SuppressKeyPress = true;
    }

    private void Accept()
    {
        if (!_text.ReadOnly)
        {
            Set(FpsTarget.Parse(_text.Text) ?? _value);
            Commit();
        }
    }

    private void Set(int value)
    {
        _value = value;
        Show(value);
    }

    private void Show(int value) => _text.Text = $"{value} FPS";

    private void Commit()
    {
        if (_value != _committed)
        {
            _committed = _value;
            Committed?.Invoke(_value);
        }
    }

    private sealed class StepButton : Button
    {
        private readonly Theme _theme;
        private readonly bool _plus;
        private System.Windows.Forms.Timer? _repeat;

        public StepButton(Theme theme, bool plus)
        {
            _theme = theme;
            _plus = plus;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public event Action? Step;

        public event Action? Done;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            Step?.Invoke();
            _repeat = new System.Windows.Forms.Timer { Interval = 400 };
            _repeat.Tick += (_, _) =>
            {
                _repeat!.Interval = 60;
                Step?.Invoke();
            };
            _repeat.Start();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            Release();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Release();
        }

        // Keyboard and screen readers; the mouse steps on the way down.
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (e is not MouseEventArgs)
            {
                Step?.Invoke();
                Done?.Invoke();
            }
        }

        protected override void Dispose(bool disposing)
        {
            _repeat?.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            var state = graphics.Save();
            graphics.TranslateTransform(-Left, -Top);
            ((FpsStepper)Parent!).PaintFrame(graphics);
            graphics.Restore(state);
            using var brush = new SolidBrush(Enabled ? _theme.Ink : _theme.Disabled);
            var length = _theme.Px(12);
            var thickness = Math.Max(1, _theme.Px(3) / 2);
            var x = (Width - length) / 2;
            var y = (Height - thickness) / 2;
            graphics.FillRectangle(brush, x, y, length, thickness);
            if (_plus)
            {
                graphics.FillRectangle(brush, (Width - thickness) / 2, (Height - length) / 2, thickness, length);
            }

            if (Focused && ShowFocusCues)
            {
                _theme.Stroke(graphics, ClientRectangle, 8, _theme.Ink, 2);
            }
        }

        private void Release()
        {
            if (_repeat is not null)
            {
                _repeat.Dispose();
                _repeat = null;
                Done?.Invoke();
            }
        }
    }
}
