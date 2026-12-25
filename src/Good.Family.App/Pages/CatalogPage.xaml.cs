using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class CatalogPage : ContentPage
{
    private readonly AppServices _services;

    public CatalogPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
        _ = ShowAsync();
    }

    private async Task ShowAsync() => await this.TryAsync(async () =>
    {
        var catalog = await _services.Catalog.GetAsync();
        var state = await _services.Catalog.GetStateAsync();
        Items.Children.Clear();
        foreach (var game in catalog.Games)
        {
            var status = game.Status switch
            {
                GameStatus.Released => AppResources.Released,
                GameStatus.Planned => AppResources.Planned,
                _ => AppResources.Retired,
            };
            Items.Children.Add(new Border
            {
                Style = (Style)Application.Current!.Resources["FamilyCard"],
                Padding = 14,
                Content = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Label { Text = Labels.Format(AppResources.CatalogTitle, game.Name, status), FontAttributes = FontAttributes.Bold },
                        new Label { Text = game.Description, Style = (Style)Application.Current.Resources["Hint"] },
                    },
                },
            });
        }

        StatusLabel.Text = Labels.Format(AppResources.CatalogStatus, When(state.LastAttempt), When(state.LastSuccess), catalog.Revision);
        ErrorLabel.Text = state.LastError;
        ErrorLabel.IsVisible = state.LastError is not null;
    });

    private static string When(DateTimeOffset? time) => time?.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture) ?? AppResources.Never;

    private async void OnRefresh(object? sender, EventArgs e)
    {
        RefreshButton.IsEnabled = false;
        await this.TryAsync(() => Task.Run(() => _services.Catalog.RefreshAsync(force: true)));
        await ShowAsync();
        RefreshButton.IsEnabled = true;
    }
}
