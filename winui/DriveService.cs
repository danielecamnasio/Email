using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Email;

/// <summary>
/// Drive in File Explorer, kept running by the app with or without its window: the engine run
/// <c>--drive-only</c> (it links the Nextcloud account <c>drive.json</c> names and follows its
/// changes) and Drive's own icon by the clock, white (dark on a light taskbar), whose menu
/// opens Drive, its folder, or quits. Started with Windows (<c>--solo-drive</c>) it is all that
/// runs; Deskloft's window opens from its icon.
/// </summary>
internal sealed class DriveService : IDisposable
{
    private readonly string _data;
    private readonly DispatcherQueue _ui;
    private readonly Action _openDrive, _quit;
    private Window? _helper;
    private Tray? _tray;
    private Process? _host;
    private bool _stopping;
    private int _restarts;
    private DateTime _restartsSince = DateTime.UtcNow;

    public DriveService(string data, DispatcherQueue ui, Action openDrive, Action quit)
    {
        _data = data;
        _ui = ui;
        _openDrive = openDrive;
        _quit = quit;
    }

    /// <summary>Whether an account is chosen for File Explorer (Settings › Drive › Esplora file).</summary>
    public static bool Wanted(string data)
    {
        try
        {
            var json = JsonNode.Parse(File.ReadAllText(Path.Combine(data, "drive.json")));
            return json?["explorer"]?.GetValue<string>() is { Length: > 0 };
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The folder File Explorer shows as Drive.</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Deskloft Drive");

    public bool Running => _host is { HasExited: false };

    /// <summary>The engine and the icon started, when an account is chosen and they aren't running.</summary>
    public void Start()
    {
        if (Running || !Wanted(_data)) { return; }
        _stopping = false;
        var exe = Path.Combine(AppContext.BaseDirectory, "deskloft-host.exe");
        if (!File.Exists(exe)) { return; }
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            // Closing its stdin ends the run (Stop).
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("--data");
        info.ArgumentList.Add(_data);
        info.ArgumentList.Add("--drive-only");
        try
        {
            var p = new Process { StartInfo = info, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, _) => { };
            p.ErrorDataReceived += (_, _) => { };
            p.Exited += (_, _) => _ui.TryEnqueue(() => OnExited(p));
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            _host = p;
        }
        catch (Exception)
        {
            _host = null;
            return;
        }
        ShowIcon();
    }

    /// <summary>The run over: it ended by itself (no account chosen any more) or stopped.
    /// One that fails is started again, a few times in ten minutes.</summary>
    private void OnExited(Process p)
    {
        if (!ReferenceEquals(p, _host)) { return; }
        _host = null;
        if (_stopping || !Wanted(_data))
        {
            HideIcon();
            return;
        }
        if (DateTime.UtcNow - _restartsSince > TimeSpan.FromMinutes(10))
        {
            _restartsSince = DateTime.UtcNow;
            _restarts = 0;
        }
        if (++_restarts > 5)
        {
            HideIcon();
            return;
        }
        var again = _ui.CreateTimer();
        again.Interval = TimeSpan.FromSeconds(5);
        again.IsRepeating = false;
        again.Tick += (_, _) => Start();
        again.Start();
    }

    private void ShowIcon()
    {
        if (_tray is not null) { return; }
        try
        {
            // A window of its own that never shows: the icon's messages come to it.
            _helper ??= new Window { Title = "Drive" };
            var light = LightTaskbar();
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", light ? "DriveTrayDark.ico" : "DriveTray.ico");
            _tray = new Tray(WinRT.Interop.WindowNative.GetWindowHandle(_helper), icon, _openDrive,
            [
                ("Apri Drive", _openDrive),
                ("Apri la cartella Drive", OpenFolder),
                (null, null),
                ("Esci", _quit),
            ], 7)
            {
                Tip = "Drive",
            };
            _tray.Shown = true;
        }
        catch (Exception)
        {
            // No notification area: Drive still works in File Explorer.
            _tray = null;
        }
    }

    private void HideIcon()
    {
        _tray?.Dispose();
        _tray = null;
    }

    private static void OpenFolder()
    {
        try
        {
            if (Directory.Exists(Folder)) { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Folder}\"") { UseShellExecute = true }); }
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Whether the taskbar is light (Windows' "default app mode" for the system).</summary>
    private static bool LightTaskbar()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The run stopped (its stdin closed, then ended if it doesn't go) and the icon taken away.</summary>
    public void Stop()
    {
        _stopping = true;
        var p = _host;
        _host = null;
        if (p is not null)
        {
            try
            {
                p.StandardInput.Close();
                if (!p.WaitForExit(5000)) { p.Kill(); }
            }
            catch (Exception)
            {
            }
        }
        HideIcon();
    }

    public void Dispose()
    {
        Stop();
        _helper?.Close();
        _helper = null;
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Whether Drive starts by itself when the user signs in to Windows.</summary>
    public static bool StartsWithWindows()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Deskloft Drive") is string;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static void SetStartsWithWindows(bool on)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) { key.SetValue("Deskloft Drive", $"\"{Environment.ProcessPath}\" --solo-drive"); }
        else { key.DeleteValue("Deskloft Drive", false); }
    }
}
