using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Windows.AppLifecycle;

namespace Email;

/// <summary>How Email is started: with a module to open (<c>--posta</c>, <c>--calendario</c>,
/// <c>--persone</c>, <c>--attivita</c>, <c>--note</c>, <c>--drive</c>, <c>--documenti</c>,
/// <c>--tabelle</c>, <c>--presentazioni</c>: the Start menu's links to each app) or a new
/// message (<c>--nuovo</c>); always in one window (a second start
/// hands its request to the window already open); and the jump list of its taskbar button.</summary>
public static class Launch
{
    /// <summary>The app's own ID for the taskbar (its button, its jump list, pinned shortcuts).</summary>
    public const string AppId = "DanieleCamnasio.Email";

    /// <summary>What the start asks for: a module's id, "new" for a new message, or null.</summary>
    public static string? Request(string? commandLine)
    {
        // A file opened from Explorer ("Apri con" Documenti, Tabelle, Presentazioni): "open:" and its path.
        if (FileIn(commandLine) is { } file) { return "open:" + file; }
        var args = (commandLine ?? "").ToLowerInvariant();
        // Drive alone, at sign-in (before --drive, which it contains).
        if (args.Contains("--solo-drive")) { return "solo-drive"; }
        if (args.Contains("--calendario")) { return "calendar"; }
        if (args.Contains("--persone")) { return "people"; }
        if (args.Contains("--attivita")) { return "tasks"; }
        if (args.Contains("--note")) { return "notes"; }
        if (args.Contains("--drive")) { return "drive"; }
        if (args.Contains("--documenti")) { return "documents"; }
        if (args.Contains("--tabelle")) { return "sheets"; }
        if (args.Contains("--presentazioni")) { return "slides"; }
        if (args.Contains("--nuovo")) { return "new"; }
        if (args.Contains("--posta")) { return "mail"; }
        return null;
    }

    /// <summary>The extensions Documenti, Tabelle and Presentazioni open, each with its module.</summary>
    public static readonly (string Module, string[] Ext)[] FileKinds =
    [
        ("documents", [".docx", ".doc", ".dotx", ".odt", ".rtf", ".txt", ".md"]),
        ("sheets", [".xlsx", ".xlsm", ".xls", ".ods", ".csv", ".tsv"]),
        ("slides", [".pptx", ".ppsx", ".potx", ".ppt", ".pps", ".pot", ".odp"]),
    ];

    /// <summary>The first argument that is a file one of the modules opens, and exists.</summary>
    private static string? FileIn(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) { return null; }
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(commandLine, "\"([^\"]*)\"|(\\S+)"))
        {
            var token = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            var ext = Path.GetExtension(token).ToLowerInvariant();
            if (ext.Length == 0 || !FileKinds.Any(k => k.Ext.Contains(ext))) { continue; }
            try
            {
                if (File.Exists(token)) { return Path.GetFullPath(token); }
            }
            catch (Exception)
            {
                // Not a path: the next argument.
            }
        }
        return null;
    }

    /// <summary>The module that opens <paramref name="path"/>, or null.</summary>
    public static string? ModuleFor(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return FileKinds.FirstOrDefault(k => k.Ext.Contains(ext)).Module;
    }

    /// <summary>Whether this start goes on: false when Email is already open, its request handed to that window.</summary>
    public static bool IsFirst(Action<string?> onRedirected)
    {
        try
        {
            var key = AppInstance.FindOrRegisterForKey("Email");
            if (!key.IsCurrent)
            {
                // The open window may come to the front.
                AllowSetForegroundWindow(key.ProcessId);
                var activated = AppInstance.GetCurrent().GetActivatedEventArgs();
                // Handed over off this thread, waiting with COM's own wait so the call can run.
                var done = CreateEventW(IntPtr.Zero, true, false, null);
                Task.Run(() =>
                {
                    try { key.RedirectActivationToAsync(activated).AsTask().Wait(); }
                    finally { SetEvent(done); }
                });
                CoWaitForMultipleObjects(0, 0xFFFFFFFF, 1, new[] { done }, out _);
                CloseHandle(done);
                return false;
            }
            key.Activated += (_, e) =>
            {
                var line = e.Data is Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs l ? l.Arguments : null;
                onRedirected(Request(line));
            };
        }
        catch (Exception)
        {
            // Without it, a second start opens a second window, as before.
        }
        return true;
    }

    /// <summary>The process's taskbar ID, before any window: its button and jump list are Email's.</summary>
    public static void SetAppId()
    {
        try { SetCurrentProcessExplicitAppUserModelID(AppId); } catch (Exception) { }
    }

    /// <summary>The jump list: right-click Email's taskbar button for a new message, the
    /// calendar or people, each starting Email (the open window) on it.</summary>
    public static void JumpList()
    {
        try
        {
            var exe = Environment.ProcessPath ?? "";
            var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
            var list = (ICustomDestinationList)new DestinationList();
            list.SetAppID(AppId);
            var riid = typeof(IObjectArray).GUID;
            list.BeginList(out _, ref riid, out _);
            var tasks = (IObjectCollection)new EnumerableObjectCollection();
            tasks.AddObject(Link(exe, "--nuovo", "Nuovo messaggio", Path.Combine(assets, "MailRail.ico")));
            tasks.AddObject(Link(exe, "--calendario", "Calendario", Path.Combine(assets, "CalendarRail.ico")));
            tasks.AddObject(Link(exe, "--persone", "Persone", Path.Combine(assets, "PeopleRail.ico")));
            tasks.AddObject(Link(exe, "--attivita", "Note", Path.Combine(assets, "TasksRail.ico")));
            list.AddUserTasks((IObjectArray)tasks);
            list.CommitList();
        }
        catch (Exception)
        {
            // A jump list is a convenience: Email works the same without it.
        }
    }

    private static IShellLinkW Link(string exe, string args, string title, string icon)
    {
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(exe);
        link.SetArguments(args);
        link.SetIconLocation(icon, 0);
        link.SetDescription(title);
        var store = (IPropertyStore)link;
        var key = new PropertyKey { Fmtid = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), Pid = 2 };
        var value = new PropVariant { Vt = 31, Pointer = Marshal.StringToCoTaskMemUni(title) };
        try
        {
            store.SetValue(ref key, ref value);
            store.Commit();
        }
        finally
        {
            Marshal.FreeCoTaskMem(value.Pointer);
        }
        return link;
    }

    // ---- Windows' own calls ----

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SetCurrentProcessExplicitAppUserModelID(string appId);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateEventW(IntPtr attributes, bool manualReset, bool initialState, string? name);

    [DllImport("kernel32.dll")]
    private static extern bool SetEvent(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ole32.dll")]
    private static extern uint CoWaitForMultipleObjects(uint flags, uint timeout, uint count, IntPtr[] handles, out uint index);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid Fmtid;
        public uint Pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Vt;
        public ushort R1, R2, R3;
        public IntPtr Pointer;
        public IntPtr Extra;
    }

    [ComImport, Guid("77f10cf0-3db5-4966-b520-b7c54fd35ed6"), ClassInterface(ClassInterfaceType.None)]
    private class DestinationList { }

    [ComImport, Guid("2d3468c1-36a7-43b6-ac24-d3f02fd9607a"), ClassInterface(ClassInterfaceType.None)]
    private class EnumerableObjectCollection { }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046"), ClassInterface(ClassInterfaceType.None)]
    private class ShellLink { }

    [ComImport, Guid("6332debf-87b5-4670-90c0-5e57b408a49e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICustomDestinationList
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
        void BeginList(out uint minSlots, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object removed);
        void AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string category, IObjectArray items);
        void AppendKnownCategory(int category);
        void AddUserTasks(IObjectArray tasks);
        void CommitList();
        void GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object removed);
        void DeleteList([MarshalAs(UnmanagedType.LPWStr)] string appId);
        void AbortList();
    }

    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        void GetCount(out uint count);
        void GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);
    }

    [ComImport, Guid("5632b1a4-e38a-400a-928a-d4cd63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectCollection
    {
        void GetCount(out uint count);
        void GetAt(uint index, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);
        void AddObject([MarshalAs(UnmanagedType.Interface)] object item);
        void AddFromArray(IObjectArray items);
        void RemoveObjectAt(uint index);
        void Clear();
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int max, IntPtr data, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }
}
