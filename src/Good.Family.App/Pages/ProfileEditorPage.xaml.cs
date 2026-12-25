using Good.Family.App.Controls;
using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class ProfileEditorPage : ContentPage
{
    private static readonly (string Text, AutoLockDelay Value)[] Locks =
    [
        (AppResources.LockImmediately, AutoLockDelay.Immediately),
        (AppResources.LockOneMinute, AutoLockDelay.OneMinute),
        (AppResources.LockFiveMinutes, AutoLockDelay.FiveMinutes),
        (AppResources.LockFifteenMinutes, AutoLockDelay.FifteenMinutes),
        (AppResources.LockNever, AutoLockDelay.Never),
    ];

    private readonly AppServices _services;
    private readonly ProfileDetails? _original;
    private readonly Func<Task> _closed;
    private readonly bool _hasFamilyPin;
    private readonly LimitPicker _weekday;
    private readonly LimitPicker _weekend;
    private readonly Dictionary<string, (Switch Allowed, LimitPicker Weekday, LimitPicker Weekend)> _games = [];
    private AvatarRef _avatar;
    private byte[]? _newPhoto;
    private bool _dirty;
    private bool _closing;

    public ProfileEditorPage(AppServices services, ProfileDetails? profile, bool hasFamilyPin, GameCatalog catalog, Func<Task> closed)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _services = services;
        _original = profile;
        _hasFamilyPin = hasFamilyPin;
        _closed = closed;
        InitializeComponent();
        TitleLabel.Text = profile is null ? AppResources.AddFamilyMember : AppResources.EditProfile;
        ExistingActions.IsVisible = profile is not null;
        NameEntry.Text = profile?.Name;
        Pin.Pin = profile?.Pin;
        PreventDeletes.IsToggled = profile?.PreventInGameDeletes ?? false;
        foreach (var (text, _) in Locks)
        {
            LockPicker.Items.Add(text);
        }

        LockPicker.SelectedIndex = Array.FindIndex(Locks, l => l.Value == (profile?.AutoLock ?? AutoLockDelay.FiveMinutes));
        _avatar = profile?.Avatar ?? new AvatarRef(AvatarKind.Illustration, AvatarCatalog.DefaultId);
        ShowAvatar();

        var combined = profile?.Combined ?? WeeklyAllowance.Unlimited;
        CombinedLimits.Children.Add(_weekday = new LimitPicker(AppResources.AllGames, AppResources.Weekdays, combined.Weekday));
        CombinedLimits.Children.Add(_weekend = new LimitPicker(AppResources.AllGames, AppResources.Weekends, combined.Weekend));
        _weekday.Changed += OnEdited;
        _weekend.Changed += OnEdited;

        foreach (var game in CatalogRows.Build(catalog, profile?.Games.Keys ?? []))
        {
            Games.Children.Add(BuildGame(game, profile?.Games.GetValueOrDefault(game.Id) ?? GamePolicy.Default));
        }

        Pin.Changed += OnEdited;
        _dirty = false;
    }

    protected override bool OnBackButtonPressed()
    {
        _ = CancelAsync();
        return true;
    }

    private View BuildGame(GameRow game, GamePolicy policy)
    {
        var allowed = new Switch { IsToggled = !policy.Blocked, VerticalOptions = LayoutOptions.Center, AutomationId = "allow-" + game.Id };
        allowed.SetDynamicResource(Switch.OnColorProperty, "FamilyAccent");
        SemanticProperties.SetDescription(allowed, Labels.Format(AppResources.A11yGameAllowed, game.Name));
        var state = new Label { Text = policy.Blocked ? AppResources.Blocked : AppResources.Allowed, VerticalOptions = LayoutOptions.Center };
        var weekday = new LimitPicker(game.Name, AppResources.Weekdays, policy.Allowance.Weekday);
        var weekend = new LimitPicker(game.Name, AppResources.Weekends, policy.Allowance.Weekend);
        weekday.Changed += OnEdited;
        weekend.Changed += OnEdited;
        var limits = new VerticalStackLayout { Spacing = 8, IsVisible = !policy.Blocked, Children = { weekday, weekend } };
        allowed.Toggled += (_, e) =>
        {
            // Limits of a blocked game are hidden, not lost.
            limits.IsVisible = e.Value;
            state.Text = e.Value ? AppResources.Allowed : AppResources.Blocked;
            _dirty = true;
        };
        _games[game.Id] = (allowed, weekday, weekend);

        var note = game.Status switch
        {
            GameStatus.Planned => AppResources.Planned,
            GameStatus.Retired => AppResources.Retired,
            null => AppResources.NotInCatalog,
            _ => null,
        };
        var title = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { new Label { Text = game.Name, FontAttributes = FontAttributes.Bold } } };
        if (note is not null)
        {
            title.Children.Add(new Label { Text = note, Style = (Style)Application.Current!.Resources["Hint"] });
        }

        var header = new Grid { ColumnSpacing = 8, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto)] };
        header.Add(title);
        header.Add(state, 1);
        header.Add(allowed, 2);
        return new Border
        {
            Style = (Style)Application.Current!.Resources["FamilyCard"],
            Padding = 14,
            Content = new VerticalStackLayout { Spacing = 8, Children = { header, limits } },
        };
    }

    private void ShowAvatar() => _ = Avatar.ShowAsync(
        _newPhoto is null ? _avatar : _avatar with { PhotoRevision = 1 },
        () => _newPhoto is not null ? Task.FromResult<byte[]?>(_newPhoto)
            : _original is not null ? _services.Store.GetPhotoAsync(_original.Id)
            : Task.FromResult<byte[]?>(null));

    private void OnEdited(object? sender, EventArgs e) => _dirty = true;

    private void OnPreventDeletes(object? sender, ToggledEventArgs e)
    {
        // Without a Family PIN nobody could approve a delete inside a game.
        NeedsFamilyPin.IsVisible = e.Value && !_hasFamilyPin;
        _dirty = true;
    }

    private async void OnChangeAvatar(object? sender, EventArgs e) => await Navigation.PushModalAsync(new AvatarPickerPage(_avatar, (avatar, photo) =>
    {
        _avatar = avatar;
        _newPhoto = photo ?? _newPhoto;
        _dirty = true;
        ShowAvatar();
    }));

    private async void OnCancel(object? sender, EventArgs e) => await CancelAsync();

    private async Task CancelAsync()
    {
        if (!_dirty || await DisplayAlertAsync(AppResources.DiscardTitle, AppResources.DiscardText, AppResources.Discard, AppResources.KeepEditing))
        {
            await CloseAsync();
        }
    }

    private async Task CloseAsync()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        await Navigation.PopModalAsync();
        await _closed();
    }

    private async void OnDone(object? sender, EventArgs e)
    {
        DoneButton.IsEnabled = false;
        var saved = await this.TryAsync(async () =>
        {
            var edit = new ProfileEdit(
                ProfileRules.NormalizeName(NameEntry.Text),
                _avatar.Kind,
                _avatar.AssetId,
                PinRules.Normalize(Pin.Pin),
                Locks[Math.Max(0, LockPicker.SelectedIndex)].Value,
                new WeeklyAllowance(_weekday.Read(), _weekend.Read()),
                _games.ToDictionary(g => g.Key, g => new GamePolicy(!g.Value.Allowed.IsToggled, new WeeklyAllowance(g.Value.Weekday.Read(), g.Value.Weekend.Read()))))
            {
                PreventInGameDeletes = PreventDeletes.IsToggled,
                NewPhoto = _avatar.Kind == AvatarKind.Photo ? _newPhoto : null,
            };
            if (_original is null)
            {
                await _services.Store.CreateProfileAsync(edit);
            }
            else
            {
                await _services.Store.UpdateProfileAsync(_original.Id, edit, _original.Revision);
            }
        });
        DoneButton.IsEnabled = true;
        if (saved)
        {
            await CloseAsync();
        }
    }

    private async void OnExtraTime(object? sender, EventArgs e) => await Navigation.PushModalAsync(new ExtraTimePage(_services, _original!));

    private async void OnArchive(object? sender, EventArgs e)
    {
        if (await DisplayAlertAsync(Labels.Format(AppResources.ArchiveTitle, _original!.Name), AppResources.ArchiveText, AppResources.Archive, AppResources.Cancel)
            && await this.TryAsync(() => _services.Store.SetArchivedAsync(_original.Id, true)))
        {
            await CloseAsync();
        }
    }

    private async void OnDelete(object? sender, EventArgs e)
    {
        if (await DeleteConfirmation.AskAsync(this, _original!) && await this.TryAsync(() => _services.Store.DeleteProfileAsync(_original!.Id)))
        {
            await CloseAsync();
        }
    }
}

internal static class DeleteConfirmation
{
    public static Task<bool> AskAsync(Page page, ProfileDetails profile) => page.DisplayAlertAsync(
        Labels.Format(AppResources.DeleteTitle, profile.Name),
        AppResources.DeleteText,
        AppResources.DeletePermanently,
        AppResources.Cancel);
}
