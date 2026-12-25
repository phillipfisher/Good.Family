using Good.Family.App.Pages;
using Good.Family.App.Services;
using Good.Family.Client;
using Good.Family.Core;

namespace Good.Family.App;

public partial class App : Application
{
    private readonly AppServices _services;

    public App(AppServices services)
    {
        _services = services;
        InitializeComponent();
        FamilyTheme.Default.Apply(this);
        TemporaryFiles.ClearAll();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var home = new HomePage(_services);
        var window = new Window(new NavigationPage(home)) { Title = AppResources.AppName };
        window.Resumed += (_, _) =>
        {
            _ = home.RefreshAsync();
            _ = RefreshCatalogAsync();
        };
        _ = RefreshCatalogAsync();

        // "Daily while running": the service itself skips attempts that come too early.
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromHours(1);
        timer.Tick += (_, _) => _ = RefreshCatalogAsync();
        timer.Start();
        return window;
    }

    /// <summary>Silent by design; results and errors are only shown on the Game Catalog page.</summary>
    private async Task RefreshCatalogAsync()
    {
        try
        {
            await Task.Run(() => _services.Catalog.RefreshAsync(force: false));
        }
        catch (Exception ex) when (ex is FamilyStoreException or OperationCanceledException)
        {
        }
    }
}
