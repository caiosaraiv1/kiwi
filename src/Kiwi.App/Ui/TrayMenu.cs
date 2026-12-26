using System.Runtime.InteropServices;

namespace Kiwi.App.Ui;

/// <summary>
/// A native popup menu with owner-drawn items, to have the two-line header of the design and follow the
/// dark theme. Windows keeps the keyboard handling; screen readers get the texts through MSAAMENUINFO.
/// </summary>
internal sealed class TrayMenu : IDisposable
{
    private const uint MsaaSignature = 0xAA0DF00D;

    private readonly IReadOnlyList<MenuEntry> _entries;
    private readonly List<nint> _allocations = [];
    private readonly uint _dpi;
    private readonly Colors _colors;
    private readonly nint _font;
    private readonly nint _boldFont;
    private readonly nint _smallFont;
    private readonly nint _background;
    private readonly nint _menu;
    private nint _roundedWindow;

    public TrayMenu(IReadOnlyList<MenuEntry> entries, uint dpi)
    {
        _entries = entries;
        _dpi = dpi;
        _colors = Colors.Current();
        _font = Font(14, 400);
        _boldFont = Font(14, 600);
        _smallFont = Font(13, 400);
        _background = Native.CreateSolidBrush(_colors.Background);

        _menu = Native.CreatePopupMenu();
        var info = new Native.MenuInfo { Size = Marshal.SizeOf<Native.MenuInfo>(), Mask = 0x02 /* MIM_BACKGROUND */, Background = _background };
        Native.SetMenuInfo(_menu, ref info);

        for (var i = 0; i < entries.Count; i++)
        {
            Insert(i, entries[i]);
        }
    }

    /// <summary>Shows the menu above and to the left of the point, and waits for the choice.</summary>
    public MenuCommand Show(nint owner, int x, int y)
    {
        // Without this the menu does not close when the user clicks elsewhere.
        Native.SetForegroundWindow(owner);
        const uint rightAlign = 0x0008, bottomAlign = 0x0020, returnCommand = 0x0100, rightButton = 0x0002;
        var id = Native.TrackPopupMenuEx(_menu, rightAlign | bottomAlign | returnCommand | rightButton, x, y, owner, 0);
        Native.PostMessageW(owner, Native.WM_NULL, 0, 0);
        return id > 0 && _entries[id - 1] is MenuEntry.Item item ? item.Command : MenuCommand.None;
    }

    public void Measure(nint lParam)
    {
        var measure = Marshal.PtrToStructure<Native.MeasureItem>(lParam);
        var entry = _entries[(int)measure.ItemId - 1];
        // Windows adds room for a check mark to the width it is given.
        measure.Width = (uint)(Scale(312) - Native.GetSystemMetricsForDpi(Native.SM_CXMENUCHECK, _dpi));
        measure.Height = (uint)Scale(entry switch { MenuEntry.Header => 56, MenuEntry.Separator => 9, _ => 36 });
        Marshal.StructureToPtr(measure, lParam, false);
    }

    public void Draw(nint lParam)
    {
        var draw = Marshal.PtrToStructure<Native.DrawItem>(lParam);
        var context = draw.Context;
        var rect = draw.Rect;
        var oldPen = Native.SelectObject(context, Native.GetStockObject(8 /* NULL_PEN */));
        var oldBrush = Native.SelectObject(context, _background);
        Native.FillRect(context, ref rect, _background);
        Native.SetBkMode(context, 1 /* TRANSPARENT */);

        var left = rect.Left + Scale(12);
        var right = rect.Right - Scale(12);
        switch (_entries[(int)draw.ItemId - 1])
        {
            case MenuEntry.Header header:
                Text(context, header.Title, _boldFont, _colors.Text, left, rect.Top + Scale(8), right, Scale(20));
                Text(context, header.Detail, _smallFont, _colors.Secondary, left, rect.Top + Scale(30), right, Scale(18));
                break;

            case MenuEntry.Separator:
                var line = new Native.Rect { Left = rect.Left, Right = rect.Right, Top = rect.Top + Scale(4) };
                line.Bottom = line.Top + Math.Max(1, Scale(1));
                Fill(context, line, _colors.Line);
                break;

            case MenuEntry.Item item:
                var selected = (draw.State & Native.ODS_SELECTED) != 0;
                if (selected)
                {
                    var brush = Native.CreateSolidBrush(_colors.Hover);
                    var previous = Native.SelectObject(context, brush);
                    Native.RoundRect(context, rect.Left, rect.Top, rect.Right + 1, rect.Bottom + 1, Scale(8), Scale(8));
                    Native.SelectObject(context, previous);
                    Native.DeleteObject(brush);
                }

                var color = !item.Enabled ? _colors.Disabled : selected ? _colors.HoverText : _colors.Text;
                Text(context, item.Text, _font, color, left, rect.Top, right, rect.Bottom - rect.Top);
                break;
        }

        Native.SelectObject(context, oldPen);
        Native.SelectObject(context, oldBrush);
    }

    /// <summary>Rounds the corners of the menu window, which only exists once the menu is shown.</summary>
    public void Round(nint menuWindow)
    {
        if (menuWindow == _roundedWindow)
        {
            return;
        }

        _roundedWindow = menuWindow;
        var round = 2;
        Native.DwmSetWindowAttribute(menuWindow, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        var border = _colors.Line;
        Native.DwmSetWindowAttribute(menuWindow, Native.DWMWA_BORDER_COLOR, ref border, sizeof(int));
    }

    public void Dispose()
    {
        Native.DestroyMenu(_menu);
        Native.DeleteObject(_font);
        Native.DeleteObject(_boldFont);
        Native.DeleteObject(_smallFont);
        Native.DeleteObject(_background);
        _allocations.ForEach(Marshal.FreeHGlobal);
    }

    private void Insert(int index, MenuEntry entry)
    {
        var info = new Native.MenuItemInfo
        {
            Size = Marshal.SizeOf<Native.MenuItemInfo>(),
            Mask = Native.MIIM_FTYPE | Native.MIIM_ID | Native.MIIM_STATE | Native.MIIM_DATA,
            Type = Native.MFT_OWNERDRAW,
            Id = (uint)index + 1,
        };

        var spoken = entry switch
        {
            MenuEntry.Header header => $"{header.Title}. {header.Detail}",
            MenuEntry.Item item => item.Text,
            _ => null,
        };

        if (spoken is null)
        {
            info.Type |= Native.MFT_SEPARATOR;
        }
        else
        {
            if (entry is MenuEntry.Header or MenuEntry.Item { Enabled: false })
            {
                info.State = Native.MFS_DISABLED;
            }

            var text = Allocate(Marshal.StringToHGlobalUni(spoken));
            var data = Allocate(Marshal.AllocHGlobal(Marshal.SizeOf<Native.MenuAccessibility>()));
            Marshal.StructureToPtr(
                new Native.MenuAccessibility { Signature = MsaaSignature, Length = (uint)spoken.Length, Text = text }, data, false);
            info.Data = data;
        }

        Native.InsertMenuItemW(_menu, (uint)index, true, ref info);
    }

    private nint Allocate(nint memory)
    {
        _allocations.Add(memory);
        return memory;
    }

    private int Scale(int pixels) => (int)Math.Round(pixels * _dpi / 96.0);

    private nint Font(int size, int weight) =>
        Native.CreateFontW(-Scale(size), 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5 /* CLEARTYPE */, 0,
            weight == 400 ? "Segoe UI" : "Segoe UI Semibold");

    private static void Text(nint context, string text, nint font, int color, int left, int top, int right, int height)
    {
        const uint verticalCenter = 0x04, singleLine = 0x20, noPrefix = 0x800, endEllipsis = 0x8000;
        var rect = new Native.Rect { Left = left, Top = top, Right = right, Bottom = top + height };
        var previous = Native.SelectObject(context, font);
        Native.SetTextColor(context, color);
        Native.DrawTextW(context, text, -1, ref rect, verticalCenter | singleLine | noPrefix | endEllipsis);
        Native.SelectObject(context, previous);
    }

    private static void Fill(nint context, Native.Rect rect, int color)
    {
        var brush = Native.CreateSolidBrush(color);
        Native.FillRect(context, ref rect, brush);
        Native.DeleteObject(brush);
    }

    /// <summary>GDI colors (0x00BBGGRR) from the tokens of the design.</summary>
    private sealed record Colors(int Background, int Hover, int Text, int HoverText, int Secondary, int Disabled, int Line)
    {
        public static Colors Current()
        {
            if (HighContrast())
            {
                const int menu = 4, menuText = 7, highlight = 13, highlightText = 14, grayText = 17;
                return new(Native.GetSysColor(menu), Native.GetSysColor(highlight), Native.GetSysColor(menuText),
                    Native.GetSysColor(highlightText), Native.GetSysColor(menuText), Native.GetSysColor(grayText),
                    Native.GetSysColor(menuText));
            }

            // Disabled text is ink2 at 75% over the background.
            return SystemTheme.AppsAreLight
                ? new(Bgr(0xFFFFFF), Bgr(0xF3F5EE), Bgr(0x1A1C16), Bgr(0x1A1C16), Bgr(0x5F6357), Bgr(0x878A81), Bgr(0xDFE2D8))
                : new(Bgr(0x121310), Bgr(0x1B1C18), Bgr(0xF1F3EA), Bgr(0xF1F3EA), Bgr(0xA7AB9D), Bgr(0x82857A), Bgr(0x33352E));
        }

        private static int Bgr(int rgb) => (rgb & 0xFF) << 16 | (rgb & 0xFF00) | rgb >> 16;

        private static bool HighContrast()
        {
            var flags = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Accessibility\HighContrast", "Flags", "0");
            return int.TryParse(flags as string, out var value) && (value & 1) != 0;
        }
    }
}
