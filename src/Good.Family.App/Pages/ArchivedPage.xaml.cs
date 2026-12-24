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
            Items.Children.Add(MemberCard.Build(_services, profile, "Restore or delete", () => ChooseAsync(profile)));
        }

        EmptyLabel.IsVisible = archived.Count == 0;
    });

    private async Task ChooseAsync(ProfileDetails profile)
    {
        const string Restore = "Restore";
        const string Delete = "Permanently delete";
        var choice = await DisplayActionSheetAsync(profile.Name, "Cancel", Delete, Restore);
        if (choice == Restore)
        {
            await this.TryAsync(() => _services.Store.SetArchivedAsync(profile.Id, false));
        }
        else if (choice == Delete && await DeleteConfirmation.AskAsync(this, profile))
        {
            await this.TryAsync(() => _services.Store.DeleteProfileAsync(profile.Id));
        }

        await RefreshAsync();
    }
}
