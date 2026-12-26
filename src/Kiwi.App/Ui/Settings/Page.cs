using System.Drawing;
using System.Windows.Forms;

namespace Kiwi.App.Ui.Settings;

/// <summary>A scrolling tab. Its content places its children for the width it gets.</summary>
internal abstract class Page : Panel
{
    private readonly Content _content;

    protected Page(Theme theme)
    {
        Theme = theme;
        BackColor = theme.Background;
        AutoScroll = true;
        Dock = DockStyle.Fill;
        _content = new Content(this) { BackColor = theme.Background };
        Controls.Add(_content);
    }

    protected Theme Theme { get; }

    protected Control.ControlCollection Items => _content.Controls;

    /// <summary>Places the children and returns the height they take.</summary>
    protected abstract int Arrange(int width, int viewHeight);

    protected virtual void PaintContent(Graphics graphics, int width)
    {
    }

    protected void Rearrange()
    {
        PerformLayout();
        _content.Invalidate(true);
    }

    protected Label AddLabel(string text, Font font, Color color, ContentAlignment align = ContentAlignment.MiddleLeft)
    {
        var label = new Label
        {
            Text = text,
            Font = font,
            ForeColor = color,
            TextAlign = align,
            AutoEllipsis = true,
            UseMnemonic = false,
            AutoSize = false,
        };
        Items.Add(label);
        return label;
    }

    /// <summary>Places a text where the design has it, correcting for the margin labels add on the left.</summary>
    protected void Place(Label label, int x, int y, int width, int height) =>
        label.SetBounds(x - Theme.Px(3), y, width + Theme.Px(6), height);

    protected override void OnLayout(LayoutEventArgs levent)
    {
        if (_content is null)
        {
            base.OnLayout(levent);
            return;
        }

        // The width of the content depends on whether it needs the scroll bar, which depends on its height.
        var width = Width;
        var height = Arrange(width, Height);
        if (height > Height)
        {
            width -= SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi);
            height = Arrange(width, Height);
        }

        _content.SetBounds(0, AutoScrollPosition.Y, width, height);
        _content.Invalidate(true);
        // After the content has its size, or the scroll bars would follow the previous one.
        base.OnLayout(levent);
    }

    private sealed class Content : Control
    {
        private readonly Page _page;

        public Content(Page page)
        {
            _page = page;
            SetStyle(ControlStyles.ContainerControl | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnPaint(PaintEventArgs e) => _page.PaintContent(e.Graphics, Width);
    }
}
