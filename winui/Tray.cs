using System.Runtime.InteropServices;

namespace Email;

/// <summary>Email's icon in the notification area (beside the clock): a click opens the
/// window, the right click a menu (Apri Email, Nuovo messaggio, Esci); its tooltip says how
/// many messages are unread. Windows' own Shell_NotifyIcon, its messages caught on the main
/// window (SetWindowSubclass): no package of anyone else's.</summary>
internal sealed class Tray : IDisposable
{
    private const int WmApp = 0x8000;
    private const uint Callback = WmApp + 1;
    private const uint WmLButtonUp = 0x0202, WmRButtonUp = 0x0205, WmContextMenu = 0x007B, WmNull = 0x0000;
    private const uint NimAdd = 0, NimModify = 1, NimDelete = 2, NimSetVersion = 4;
    private const uint NifMessage = 1, NifIcon = 2, NifTip = 4, NifShowTip = 0x80;
    private const uint MfString = 0, MfSeparator = 0x800;
    private const uint TpmRightButton = 2, TpmReturnCmd = 0x100;
    private const int MenuOpen = 1, MenuNew = 2, MenuExit = 3;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id, UIntPtr data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(IntPtr menu, uint flags, UIntPtr id, string? text);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hWnd, IntPtr tpm);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

    private readonly IntPtr _window;
    private readonly SubclassProc _proc;
    private readonly IntPtr _icon;
    private readonly Action _open, _new, _exit;
    private bool _shown;
    private string _tip = "Email";

    public Tray(IntPtr window, string iconPath, Action open, Action newMessage, Action exit)
    {
        _window = window;
        _open = open;
        _new = newMessage;
        _exit = exit;
        // The small icon's size as Windows draws it here (16 at 100%, more on larger scales).
        var size = Math.Max(16, GetSystemMetrics(49));
        _icon = File.Exists(iconPath) ? LoadImageW(IntPtr.Zero, iconPath, 1, size, size, 0x10) : IntPtr.Zero;
        // Kept in a field: the delegate Windows calls must outlive the call that handed it over.
        _proc = Proc;
        SetWindowSubclass(_window, _proc, (UIntPtr)0xE3A1, UIntPtr.Zero);
    }

    private NotifyIconData Data(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
        hWnd = _window,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = Callback,
        hIcon = _icon,
        szTip = _tip,
        szInfo = "",
        szInfoTitle = "",
        uVersion = 4,
    };

    /// <summary>The icon shown or taken away.</summary>
    public bool Shown
    {
        get => _shown;
        set
        {
            if (value == _shown) { return; }
            var data = Data(NifMessage | NifIcon | NifTip | NifShowTip);
            if (value)
            {
                _shown = Shell_NotifyIconW(NimAdd, ref data);
                if (_shown) { Shell_NotifyIconW(NimSetVersion, ref data); }
            }
            else
            {
                Shell_NotifyIconW(NimDelete, ref data);
                _shown = false;
            }
        }
    }

    /// <summary>What the icon's tooltip says (at most 127 characters).</summary>
    public string Tip
    {
        get => _tip;
        set
        {
            var tip = value.Length > 127 ? value[..127] : value;
            if (tip == _tip) { return; }
            _tip = tip;
            if (!_shown) { return; }
            var data = Data(NifTip | NifShowTip);
            Shell_NotifyIconW(NimModify, ref data);
        }
    }

    private IntPtr Proc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (msg == Callback)
        {
            // Version 4: the event in lParam's low word.
            var what = (uint)(lParam.ToInt64() & 0xFFFF);
            if (what == WmLButtonUp) { _open(); }
            else if (what is WmRButtonUp or WmContextMenu) { ShowMenu(); }
            return IntPtr.Zero;
        }
        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) { return; }
        AppendMenuW(menu, MfString, (UIntPtr)MenuOpen, "Apri Email");
        AppendMenuW(menu, MfString, (UIntPtr)MenuNew, "Nuovo messaggio");
        AppendMenuW(menu, MfSeparator, UIntPtr.Zero, null);
        AppendMenuW(menu, MfString, (UIntPtr)MenuExit, "Esci");
        GetCursorPos(out var at);
        // As Windows asks: the window in front while its menu is open, and a message after it.
        SetForegroundWindow(_window);
        var chosen = TrackPopupMenuEx(menu, TpmRightButton | TpmReturnCmd, at.X, at.Y, _window, IntPtr.Zero);
        PostMessageW(_window, WmNull, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        switch (chosen)
        {
            case MenuOpen: _open(); break;
            case MenuNew: _new(); break;
            case MenuExit: _exit(); break;
        }
    }

    public void Dispose()
    {
        Shown = false;
        RemoveWindowSubclass(_window, _proc, (UIntPtr)0xE3A1);
        if (_icon != IntPtr.Zero) { DestroyIcon(_icon); }
    }
}
