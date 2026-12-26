using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kiwi.App.Ui.Settings;

/// <summary>Colors, fonts and measures of the light theme (tokens claro.* of the design), at one DPI.</summary>
internal sealed class Theme : IDisposable
{
    private readonly float _scale;

    public Theme(int dpi)
    {
        _scale = dpi / 96f;
        var contrast = SystemInformation.HighContrast;
        Background = contrast ? SystemColors.Window : Color.FromArgb(0xFF, 0xFF, 0xFF);
        Leaf = contrast ? SystemColors.Window : Color.FromArgb(0xF3, 0xF5, 0xEE);
        Ink = contrast ? SystemColors.WindowText : Color.FromArgb(0x1A, 0x1C, 0x16);
        Secondary = contrast ? SystemColors.WindowText : Color.FromArgb(0x5F, 0x63, 0x57);
        Disabled = contrast ? SystemColors.GrayText : Secondary;
        Line = contrast ? SystemColors.WindowText : Color.FromArgb(0xDF, 0xE2, 0xD8);
        Accent = contrast ? SystemColors.Highlight : Color.FromArgb(0x46, 0x78, 0x0F);
        OnAccent = contrast ? SystemColors.HighlightText : Color.FromArgb(0xFF, 0xFF, 0xFF);

        Body = Font("Segoe UI", 14);
        Small = Font("Segoe UI", 13);
        Strong = Font("Segoe UI Semibold", 14);
        Title = Font("Segoe UI Semibold", 22);
    }

    public Color Background { get; }
    public Color Leaf { get; }
    public Color Ink { get; }
    public Color Secondary { get; }
    public Color Disabled { get; }
    public Color Line { get; }
    public Color Accent { get; }
    public Color OnAccent { get; }

    public Font Body { get; }
    public Font Small { get; }
    public Font Strong { get; }
    public Font Title { get; }

    public int Px(int pixels) => (int)Math.Round(pixels * _scale);

    public void Dispose()
    {
        Body.Dispose();
        Small.Dispose();
        Strong.Dispose();
        Title.Dispose();
    }

    public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Fill(Graphics graphics, Rectangle bounds, int radius, Color color)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundedRectangle(bounds, Px(radius));
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }

    public void Stroke(Graphics graphics, Rectangle bounds, int radius, Color color, int width = 1)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var thickness = Math.Max(1, Px(width));
        var inset = thickness / 2f;
        using var path = RoundedRectangle(
            new RectangleF(bounds.X + inset, bounds.Y + inset, bounds.Width - thickness, bounds.Height - thickness), Px(radius));
        using var pen = new Pen(color, thickness);
        graphics.DrawPath(pen, path);
    }

    public void HorizontalLine(Graphics graphics, int left, int right, int bottom)
    {
        using var brush = new SolidBrush(Line);
        var height = Math.Max(1, Px(1));
        graphics.FillRectangle(brush, left, bottom - height, right - left, height);
    }

    private Font Font(string family, int pixels) => new(family, pixels * _scale, GraphicsUnit.Pixel);
}
