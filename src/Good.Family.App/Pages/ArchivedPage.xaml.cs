using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class ArchivedPage : ContentPage
{
    private readonly AppServices _services;

    public ArchivedPage(AppServices services)
    {
        _services = services;
        InitializeComponent();
        _ = RefreshAsync();
    }

    private async Task RefreshAsync() => await this.TryAsync(async () =>
    {
        var archived = (await _services.Store.GetOverviewAsync()).Profiles.Where(p => p.Archived).ToList();
        Items.Children.Clear();
        foreach (var profile in archived)
        {
            Items.Children.Add(MemberCard.Build(_services, profile, AppResources.RestoreOrDelete, () => ChooseAsync(profile)));
        }

        EmptyLabel.IsVisible = archived.Count == 0;
    });

    private async Task ChooseAsync(ProfileDetails profile)
    {
        var (restore, delete) = (AppResources.Restore, AppResources.PermanentlyDelete);
        var choice = await DisplayActionSheetAsync(profile.Name, AppResources.Cancel, delete, restore);
        if (choice == restore)
        {
            await this.TryAsync(() => _services.Store.SetArchivedAsync(profile.Id, false));
        }
        else if (choice == delete && await DeleteConfirmation.AskAsync(this, profile))
        {
            await this.TryAsync(() => _services.Store.DeleteProfileAsync(profile.Id));
        }

        await RefreshAsync();
    }
}
