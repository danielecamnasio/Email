using Microsoft.UI.Xaml;

namespace Email;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var sample = Environment.GetCommandLineArgs().Any(a => a == "--sample");
        _window = new MainWindow(sample);
        _window.Activate();
    }
}
