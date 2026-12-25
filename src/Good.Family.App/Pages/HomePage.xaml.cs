using Good.Family.Client.Views;
using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class HomePage : ContentPage
{
    private readonly AppServices _services;
    private bool _opening;

    public HomePage(AppServices services)
    {
        _services = services;
        InitializeComponent();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        try
        {
            var overview = await Task.Run(() => _services.Store.GetOverviewAsync());
            Members.Children.Clear();
            foreach (var profile in overview.Profiles.Where(p => !p.Archived))
            {
                Members.Children.Add(MemberCard.Build(_services, profile, Summary(profile), () => EditAsync(profile.Id)));
            }

            EmptyLabel.IsVisible = Members.Children.Count == 0;
            ErrorLabel.IsVisible = RetryButton.IsVisible = false;
        }
        catch (FamilyStoreException ex)
        {
            // Never shown as an empty family.
            Members.Children.Clear();
            EmptyLabel.IsVisible = false;
            ErrorLabel.Text = ex.Message;
            ErrorLabel.IsVisible = RetryButton.IsVisible = true;
        }
    }

    private static string Summary(ProfileDetails p)
    {
        var parts = new List<string> { p.Pin is null ? AppResources.NoPin : AppResources.Pin };
        if (p.Combined != WeeklyAllowance.Unlimited)
        {
            parts.Add(Labels.Format(AppResources.SummaryLimits, PageActions.Describe(p.Combined.Weekday), PageActions.Describe(p.Combined.Weekend)));
        }

        var blocked = p.Games.Values.Count(g => g.Blocked);
        if (blocked > 0)
        {
            parts.Add(blocked == 1 ? AppResources.SummaryOneGameOff : Labels.Format(AppResources.SummaryGamesOff, blocked));
        }

        if (p.PreventInGameDeletes)
        {
            parts.Add(AppResources.SummaryDeletesOff);
        }

        return string.Join(" · ", parts);
    }

    private async Task EditAsync(Guid? id)
    {
        if (_opening)
        {
            return; // One editor per tap, so a double tap cannot edit the same profile twice.
        }

        _opening = true;
        await OpenEditorAsync(id);
        _opening = false;
    }

    private async Task OpenEditorAsync(Guid? id) => await this.TryAsync(async () =>
    {
        var family = await _services.Store.GetOverviewAsync();
        var profile = id is null ? null : family.Profiles.FirstOrDefault(p => p.Id == id);
        var catalog = await _services.GetGamesAsync();
        await Navigation.PushModalAsync(new ProfileEditorPage(_services, profile, family.Settings.FamilyPin is not null, catalog, RefreshAsync));
    });

    private async void OnAdd(object? sender, EventArgs e) => await EditAsync(null);

    private async void OnRetry(object? sender, EventArgs e) => await RefreshAsync();

    private async void OnSettings(object? sender, EventArgs e) => await Navigation.PushAsync(new SettingsPage(_services));

    private async void OnFamilyPin(object? sender, EventArgs e) => await Navigation.PushAsync(new FamilyPinPage(_services));

    private async void OnBackup(object? sender, EventArgs e) => await Navigation.PushAsync(new BackupPage(_services));

    private async void OnArchived(object? sender, EventArgs e) => await Navigation.PushAsync(new ArchivedPage(_services));

    private async void OnCatalog(object? sender, EventArgs e) => await Navigation.PushAsync(new CatalogPage(_services));
}

internal static class MemberCard
{
    public static View Build(AppServices services, ProfileDetails profile, string summary, Func<Task> open)
    {
        var avatar = new AvatarView { Size = 72 };
        _ = avatar.ShowAsync(profile.Avatar, () => services.Store.GetPhotoAsync(profile.Id));
        var name = new Label { Text = profile.Name, FontAttributes = FontAttributes.Bold, FontSize = 18 };
        var detail = new Label { Text = summary, FontSize = 14 };
        detail.SetDynamicResource(Label.TextColorProperty, "FamilyMuted");
        AutomationProperties.SetIsInAccessibleTree(name, false);
        AutomationProperties.SetIsInAccessibleTree(detail, false);
        var grid = new Grid
        {
            Padding = 12,
            ColumnSpacing = 12,
            ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };
        grid.Add(avatar);
        grid.Add(new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Spacing = 2, Children = { name, detail } }, 1);
        var chevron = new Label { Text = "›", FontSize = 26, VerticalOptions = LayoutOptions.Center };
        AutomationProperties.SetIsInAccessibleTree(chevron, false);
        grid.Add(chevron, 2);

        var button = new Button { BackgroundColor = Colors.Transparent, CornerRadius = 18, AutomationId = "member-" + profile.Name };
        SemanticProperties.SetDescription(button, $"{profile.Name}, {summary}");
        button.Clicked += async (_, _) => await open();
        return new Border
        {
            Style = (Style)Application.Current!.Resources["FamilyCard"],
            Content = new Grid { Children = { grid, button } },
        };
    }
}
