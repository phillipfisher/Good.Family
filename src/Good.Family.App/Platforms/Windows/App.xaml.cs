using Good.Family.Client;
using Microsoft.Windows.AppLifecycle;

namespace Good.Family.App.WinUI;

public partial class App : MauiWinUIApplication
{
    public App() => InitializeComponent();

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        base.OnLaunched(args);
        try
        {
            // Lets games open this app. It is registered for the current user only.
            ActivationRegistrationManager.RegisterForProtocolActivation(FamilyPlatform.UrlScheme, string.Empty, "Good Family", string.Empty);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            // Only the shortcut from games is affected.
        }
    }
}
