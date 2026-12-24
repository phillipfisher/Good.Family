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
                GameStatus.Released => "Released",
                GameStatus.Planned => "Planned",
                _ => "Retired",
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
                        new Label { Text = $"{game.Name} · {status}", FontAttributes = FontAttributes.Bold },
                        new Label { Text = game.Description, Style = (Style)Application.Current.Resources["Hint"] },
                    },
                },
            });
        }

        StatusLabel.Text = $"Last check: {When(state.LastAttempt)}\nLast update: {When(state.LastSuccess)}\nList version {catalog.Revision}";
        ErrorLabel.Text = state.LastError;
        ErrorLabel.IsVisible = state.LastError is not null;
    });

    private static string When(DateTimeOffset? time) => time?.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture) ?? "never";

    private async void OnRefresh(object? sender, EventArgs e)
    {
        RefreshButton.IsEnabled = false;
        await this.TryAsync(() => Task.Run(() => _services.Catalog.RefreshAsync(force: true)));
        await ShowAsync();
        RefreshButton.IsEnabled = true;
    }
}
