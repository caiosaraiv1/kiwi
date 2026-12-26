using System.Runtime.InteropServices;

namespace Kiwi.App.Ui;

internal static class Native
{
    public const int WM_NULL = 0x0000, WM_CLOSE = 0x0010, WM_SETTINGCHANGE = 0x001A, WM_DRAWITEM = 0x002B,
        WM_MEASUREITEM = 0x002C, WM_CONTEXTMENU = 0x007B, WM_DISPLAYCHANGE = 0x007E, WM_TIMER = 0x0113,
        WM_ENTERIDLE = 0x0121, WM_DPICHANGED = 0x02E0, WM_USER = 0x0400, WM_APP = 0x8000;

    public const int NIN_SELECT = WM_USER, NIN_KEYSELECT = WM_USER + 1, NIN_BALLOONHIDE = WM_USER + 3,
        NIN_BALLOONTIMEOUT = WM_USER + 4, NIN_BALLOONUSERCLICK = WM_USER + 5;

    public const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    public const int NIF_MESSAGE = 0x01, NIF_ICON = 0x02, NIF_TIP = 0x04, NIF_INFO = 0x10, NIF_SHOWTIP = 0x80;
    public const int NIIF_USER = 0x04, NIIF_NOSOUND = 0x10, NIIF_LARGE_ICON = 0x20, NIIF_RESPECT_QUIET_TIME = 0x80;

    public const uint MIIM_STATE = 0x01, MIIM_ID = 0x02, MIIM_DATA = 0x20, MIIM_STRING = 0x40, MIIM_FTYPE = 0x100;
    public const uint MFT_OWNERDRAW = 0x100, MFT_SEPARATOR = 0x800, MFS_DISABLED = 0x3;
    public const uint ODS_SELECTED = 0x01;

    public const int SM_CXSMICON = 49, SM_CXICON = 11, SM_CXMENUCHECK = 71;
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;

    public delegate nint WindowProc(nint window, uint message, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WindowClass
    {
        public uint Style;
        public WindowProc Proc;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public string? MenuName;
        public string ClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Msg
    {
        public nint Window;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public Point Point;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NotifyIconData
    {
        public int Size;
        public nint Window;
        public int Id;
        public int Flags;
        public int CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State;
        public int StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public int InfoFlags;
        public Guid GuidItem;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MenuItemInfo
    {
        public int Size;
        public uint Mask;
        public uint Type;
        public uint State;
        public uint Id;
        public nint SubMenu;
        public nint CheckedBitmap;
        public nint UncheckedBitmap;
        public nint Data;
        public nint TypeData;
        public uint Length;
        public nint Bitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MenuInfo
    {
        public int Size;
        public uint Mask;
        public uint Style;
        public uint MaxHeight;
        public nint Background;
        public uint HelpId;
        public nint Data;
    }

    /// <summary>MSAAMENUINFO: how screen readers get the text of an owner-drawn menu item.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MenuAccessibility
    {
        public uint Signature;
        public uint Length;
        public nint Text;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MeasureItem
    {
        public uint ControlType;
        public uint ControlId;
        public uint ItemId;
        public uint Width;
        public uint Height;
        public nint Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DrawItem
    {
        public uint ControlType;
        public uint ControlId;
        public uint ItemId;
        public uint Action;
        public uint State;
        public nint ItemWindow;
        public nint Context;
        public Rect Rect;
        public nint Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IconInfo
    {
        public int IsIcon;
        public int HotspotX;
        public int HotspotY;
        public nint Mask;
        public nint Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfo
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ColorsUsed;
        public int ColorsImportant;
    }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern ushort RegisterClassW(ref WindowClass windowClass);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    public static extern bool UnregisterClassW(string className, nint instance);

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CreateWindowExW(int exStyle, string className, string? name, int style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32")] public static extern bool DestroyWindow(nint window);
    [DllImport("user32")] public static extern nint DefWindowProcW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32")] public static extern int GetMessageW(out Msg message, nint window, uint min, uint max);
    [DllImport("user32")] public static extern bool TranslateMessage(ref Msg message);
    [DllImport("user32")] public static extern nint DispatchMessageW(ref Msg message);
    [DllImport("user32")] public static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string className, string? name);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32")] public static extern bool AllowSetForegroundWindow(uint processId);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] public static extern bool ChangeWindowMessageFilterEx(nint window, uint message, uint action, nint info);
    [DllImport("user32")] public static extern nint SetTimer(nint window, nint id, uint milliseconds, nint proc);
    [DllImport("user32")] public static extern bool KillTimer(nint window, nint id);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int MessageBoxW(nint window, string text, string caption, uint type);

    [DllImport("shell32", CharSet = CharSet.Unicode)]
    public static extern bool Shell_NotifyIconW(int message, ref NotifyIconData data);

    [DllImport("user32")] public static extern nint CreatePopupMenu();
    [DllImport("user32")] public static extern bool DestroyMenu(nint menu);
    [DllImport("user32")] public static extern bool InsertMenuItemW(nint menu, uint item, bool byPosition, ref MenuItemInfo info);
    [DllImport("user32")] public static extern bool SetMenuInfo(nint menu, ref MenuInfo info);
    [DllImport("user32")] public static extern bool EndMenu();
    [DllImport("user32")] public static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);

    [DllImport("user32")] public static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
    [DllImport("user32")] public static extern uint GetDpiForWindow(nint window);
    [DllImport("user32")] public static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32")] public static extern int GetSysColor(int index);

    [DllImport("user32")] public static extern nint CreateIconIndirect(ref IconInfo info);
    [DllImport("user32")] public static extern bool DestroyIcon(nint icon);
    [DllImport("gdi32")] public static extern nint CreateDIBSection(nint context, ref BitmapInfo info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] public static extern nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte[] bits);
    [DllImport("gdi32")] public static extern bool DeleteObject(nint handle);
    [DllImport("gdi32")] public static extern nint CreateSolidBrush(int color);
    [DllImport("gdi32")] public static extern nint SelectObject(nint context, nint handle);
    [DllImport("gdi32", CharSet = CharSet.Unicode)]
    public static extern nint CreateFontW(int height, int width, int escapement, int orientation, int weight, int italic,
        int underline, int strikeOut, int charSet, int outPrecision, int clipPrecision, int quality, int pitchAndFamily, string face);
    [DllImport("gdi32")] public static extern int SetTextColor(nint context, int color);
    [DllImport("gdi32")] public static extern int SetBkMode(nint context, int mode);
    [DllImport("gdi32")] public static extern nint GetStockObject(int index);
    [DllImport("gdi32")] public static extern bool RoundRect(nint context, int left, int top, int right, int bottom, int width, int height);
    [DllImport("user32")] public static extern int FillRect(nint context, ref Rect rect, nint brush);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int DrawTextW(nint context, string text, int length, ref Rect rect, uint format);

    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    [DllImport("kernel32")] public static extern nint GetModuleHandleW(nint name);
    [DllImport("kernel32")] public static extern nint GetCurrentProcess();
    [DllImport("kernel32")] public static extern bool SetProcessWorkingSetSize(nint process, nint minimum, nint maximum);

    /// <summary>Creates an icon from straight-alpha pixels, top row first. Release it with DestroyIcon.</summary>
    public static nint CreateIcon(uint[] pixels, int size)
    {
        var header = new BitmapInfo { Size = Marshal.SizeOf<BitmapInfo>(), Width = size, Height = -size, Planes = 1, BitCount = 32 };
        var color = CreateDIBSection(0, ref header, 0, out var bits, 0, 0);
        Marshal.Copy((int[])(object)pixels, 0, bits, pixels.Length);
        var mask = CreateBitmap(size, size, 1, 1, new byte[(size + 15) / 16 * 2 * size]);
        var info = new IconInfo { IsIcon = 1, Mask = mask, Color = color };
        var icon = CreateIconIndirect(ref info);
        DeleteObject(color);
        DeleteObject(mask);
        return icon;
    }
}
