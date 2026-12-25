namespace Good.Family.App.Pages;

public partial class FamilyPinPage : ContentPage
{
    private readonly AppServices _services;

    public FamilyPinPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
        _ = this.TryAsync(async () => Pin.Pin = (await _services.Store.GetOverviewAsync()).Settings.FamilyPin);
    }

    private async void OnSave(object? sender, EventArgs e) => await this.TryAsync(async () =>
    {
        await _services.Store.SetFamilyPinAsync(Pin.Pin);
        StatusLabel.Text = string.IsNullOrEmpty(Pin.Pin) ? AppResources.FamilyPinOff : AppResources.Saved;
        SemanticScreenReader.Default.Announce(StatusLabel.Text);
    });
}
