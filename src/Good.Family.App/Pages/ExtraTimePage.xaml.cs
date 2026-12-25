using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class ExtraTimePage : ContentPage
{
    private readonly AppServices _services;
    private readonly Guid _profileId;
    private readonly List<string?> _scopes = [null];

    public ExtraTimePage(AppServices services, ProfileDetails profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _services = services;
        _profileId = profile.Id;
        InitializeComponent();
        TitleLabel.Text = Labels.Format(AppResources.ExtraTimeFor, profile.Name);
        foreach (var choice in TimeGrant.Choices)
        {
            var button = new Button
            {
                Text = choice.Minutes is { } m ? Labels.Format(AppResources.AddMinutes, m) : AppResources.UnlimitedToday,
                Style = (Style)Application.Current!.Resources["FamilySecondary"],
                Margin = new Thickness(0, 0, 8, 8),
            };
            button.Clicked += async (_, _) => await ChangeAsync(() => _services.Store.GrantTodayAsync(_profileId, Scope, choice));
            Choices.Children.Add(button);
        }

        ScopePicker.Items.Add(AppResources.AllGamesTogether);
        _ = LoadGamesAsync();
    }

    private string? Scope => _scopes[Math.Max(0, ScopePicker.SelectedIndex)];

    private async Task LoadGamesAsync() => await this.TryAsync(async () =>
    {
        foreach (var game in (await _services.GetGamesAsync()).Games)
        {
            _scopes.Add(game.Id);
            ScopePicker.Items.Add(game.Name);
        }

        ScopePicker.SelectedIndex = 0;
    });

    private async void OnScope(object? sender, EventArgs e) => await ChangeAsync(() => _services.Store.GetAllowanceTodayAsync(_profileId, Scope));

    private async void OnClear(object? sender, EventArgs e) => await ChangeAsync(() => _services.Store.ClearGrantTodayAsync(_profileId, Scope));

    private async void OnClose(object? sender, EventArgs e) => await Navigation.PopModalAsync();

    private async Task ChangeAsync(Func<Task<AllowanceToday>> action) => await this.TryAsync(async () =>
    {
        var today = await action();
        StatusLabel.Text = today.Limit is null ? AppResources.NoLimitToday
            : today.Exception.Unlimited ? AppResources.UnlimitedRestOfToday
            : Labels.Format(AppResources.LeftToday, PageActions.Describe(TimeSpan.FromMinutes(Math.Ceiling(today.Remaining!.Value.TotalMinutes))));
        Choices.IsVisible = today.Limit is not null && !today.Exception.Unlimited;
        ClearButton.IsVisible = today.Exception != DailyExtra.None;
        SemanticScreenReader.Default.Announce(StatusLabel.Text);
    });
}
