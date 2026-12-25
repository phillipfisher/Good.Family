using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class SettingsPage : ContentPage
{
    private readonly AppServices _services;
    private bool _loaded;

    public SettingsPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
        VersionLabel.Text = Labels.Format(AppResources.AboutVersion, AppInfo.Current.VersionString, AppInfo.Current.BuildString);
        _ = LoadAsync();
    }

    private async Task LoadAsync() => _loaded = await this.TryAsync(async () =>
    {
        var startup = (await _services.Store.GetOverviewAsync()).Settings.Startup;
        Remember.IsChecked = startup == StartupBehavior.RememberLastPlayer;
        AlwaysAsk.IsChecked = !Remember.IsChecked;
    });

    private async void OnChanged(object? sender, CheckedChangedEventArgs e)
    {
        if (_loaded)
        {
            await this.TryAsync(() => _services.Store.SetStartupBehaviorAsync(e.Value ? StartupBehavior.RememberLastPlayer : StartupBehavior.AlwaysShowPicker));
        }
    }

    private async void OnPrivacy(object? sender, EventArgs e) => await Navigation.PushAsync(InfoPage.Privacy());

    private async void OnLicenses(object? sender, EventArgs e) => await Navigation.PushAsync(InfoPage.Licenses());
}
