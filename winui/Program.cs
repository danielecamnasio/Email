using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Email;

/// <summary>
/// The start of the app, in place of the one XAML generates: what stops it from starting is
/// written to %LOCALAPPDATA%\Email\errori.log and shown in a message, never a silent exit.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception);
        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Launch.SetAppId();
            // Email already open: what this start asks for goes to its window, and this one ends.
            if (!Launch.IsFirst(App.Redirected)) { return 0; }
            Application.Start(_ =>
            {
                var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                var app = new App();
                app.UnhandledException += (_, e) => { Report(e.Exception); e.Handled = true; };
            });
            return 0;
        }
        catch (Exception e)
        {
            Report(e);
            return 1;
        }
    }

    /// <summary>The log file of what went wrong.</summary>
    public static string LogFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Email", "errori.log");

    /// <summary>Writes <paramref name="e"/> to the log and shows it.</summary>
    public static void Report(Exception? e)
    {
        var text = e?.ToString() ?? "Errore sconosciuto";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // The message below still says it.
        }
        MessageBoxW(IntPtr.Zero, $"Email si è fermata per un errore.\n\n{e?.Message}\n\nDettagli in:\n{LogFile}", "Email", 0x10);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
