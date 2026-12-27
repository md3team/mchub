using Microsoft.UI.Xaml;
using MChub.Services;

namespace MChub;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        try
        {
            AppServices.Current.Initialize();
        }
        catch (Exception ex)
        {
            StartupError = ex.ToString();
        }
    }

    public static App Instance => (App)Current!;

    public Window? MainWindow { get; private set; }

    public static string? StartupError { get; private set; }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        MainWindow = new MainWindow();
        MainWindow.Activate();
        _ = AppServices.Current.RestoreHubAccountAsync();
    }
}
