using Good.Family.Core;

namespace Good.Family.Client.Views;

/// <summary>
/// Everything a player sees while no session is running: loading, picker, PIN, extra time and recoverable errors.
/// Show it whenever <see cref="FamilyClient.State"/> is not Playing. The game's own pages are only shown while it is.
/// </summary>
public sealed class FamilyGatePage : ContentPage
{
    private readonly FamilyClient _client;
    private readonly FamilyStrings _text;
    private readonly IFamilyAppLauncher _launcher;
    private PickerView? _picker;
    private (FamilyClientState State, Guid? Profile)? _shown;
    private bool _refreshing;

    public FamilyGatePage(FamilyClient client, FamilyStrings text, IFamilyAppLauncher launcher)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
        _text = text;
        _launcher = launcher;
        this.SetDynamicResource(BackgroundColorProperty, "FamilyBackground");
        NavigationPage.SetHasNavigationBar(this, false);
        ShowLoading();
        client.StateChanged += (_, _) => Dispatcher.Dispatch(() => _ = UpdateAsync());
        Loaded += (_, _) => _ = UpdateAsync();
    }

    protected override bool OnBackButtonPressed()
    {
        // Back from a PIN or extension screen returns to the picker; it never reveals the game.
        if (Content is PinView or ExtendTimeView)
        {
            _ = ShowPickerAsync(null);
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private async Task UpdateAsync()
    {
        var now = (_client.State, _client.CurrentProfile?.Id);
        if (now == _shown)
        {
            // Same screen, newer data: refresh the picker but never disturb somebody typing a PIN.
            if (_client.State == FamilyClientState.SelectingProfile && Content == _picker)
            {
                await RefreshPickerAsync();
            }

            return;
        }

        _shown = now;
        switch (_client.State)
        {
            case FamilyClientState.SelectingProfile:
                await ShowPickerAsync(EndMessage());
                break;
            case FamilyClientState.Locked when _client.CurrentProfile is { } profile:
                ShowPin(profile);
                break;
            case FamilyClientState.SaveFailed:
                Content = new NoticeView(_text.SaveFailedTitle, _text.SaveFailed, (_text.TryAgain, () => _client.RetryAsync()));
                break;
            case FamilyClientState.StoreUnavailable:
                Content = new NoticeView(
                    _text.StoreFailedTitle,
                    _client.StoreFailure?.Message ?? string.Empty,
                    (_text.TryAgain, () => _client.RetryAsync()),
                    (_text.OpenFamily, () => _launcher.OpenAsync()));
                break;
            case FamilyClientState.MigrationConflict:
                Content = new NoticeView(
                    _text.ConflictTitle,
                    _text.Conflict,
                    (_text.KeepShared, () => _client.ResolveMigrationAsync(MigrationResolution.KeepTarget)),
                    (_text.UseLocal, () => _client.ResolveMigrationAsync(MigrationResolution.UseSource)));
                break;
            default:
                ShowLoading();
                break;
        }
    }

    private string? EndMessage() => _client.LastEndReason switch
    {
        SessionEndReason.TimeExpired => _text.TimeExpired,
        SessionEndReason.Blocked => _text.NowBlocked,
        SessionEndReason.ProfileRemoved => _text.ProfileRemoved,
        SessionEndReason.StoreUnavailable => _text.StoreInterrupted,
        _ => null,
    };

    private void ShowLoading()
    {
        var label = new Label { Text = _text.Loading, HorizontalOptions = LayoutOptions.Center };
        label.SetDynamicResource(Label.TextColorProperty, "FamilyMuted");
        var spinner = new ActivityIndicator { IsRunning = true, HorizontalOptions = LayoutOptions.Center };
        spinner.SetDynamicResource(ActivityIndicator.ColorProperty, "FamilyAccent");
        Content = new VerticalStackLayout { Spacing = 12, VerticalOptions = LayoutOptions.Center, Children = { spinner, label } };
    }

    private async Task ShowPickerAsync(string? notice)
    {
        if (_picker is null)
        {
            _picker = new PickerView(_client, _text, _launcher);
            _picker.Selected += async (_, p) => await SelectAsync(p);
            _picker.AddTimeRequested += (_, p) => ShowExtend(p);
        }

        _picker.ShowNotice(notice);
        Content = _picker;
        await RefreshPickerAsync();
    }

    private async Task RefreshPickerAsync()
    {
        // Reading the picker can itself raise StateChanged, so nested refreshes are ignored.
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            if (await _client.GetPickerAsync() is { } model)
            {
                _picker!.Show(model);
            }
        }
        catch (Exception ex) when (ex is FamilyStoreException or OperationCanceledException or ObjectDisposedException)
        {
            _picker!.ShowNotice(_text.StoreFailedTitle);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task SelectAsync(ProfileSummary profile)
    {
        var result = await _client.SelectAsync(profile.Id);
        if (result.Outcome == SelectOutcome.NeedsPin)
        {
            ShowPin(profile);
        }
        else if (Explain(result.Outcome) is { } message)
        {
            await ShowPickerAsync(message);
        }
    }

    private void ShowPin(ProfileSummary profile)
    {
        var view = new PinView(_client, _text, profile);
        view.Cancelled += async (_, _) =>
        {
            await _client.SwitchPlayerAsync();
            _shown = (_client.State, _client.CurrentProfile?.Id);
            await ShowPickerAsync(null);
        };
        view.Finished += async (_, outcome) =>
        {
            if (Explain(outcome) is { } message)
            {
                await ShowPickerAsync(message);
            }
        };
        Content = view;
    }

    private void ShowExtend(ProfileSummary profile)
    {
        var view = new ExtendTimeView(_client, _text, profile);
        view.Finished += async (_, message) => await ShowPickerAsync(message);
        Content = view;
    }

    private string? Explain(SelectOutcome outcome) => outcome switch
    {
        SelectOutcome.Blocked => _text.Blocked,
        SelectOutcome.TimeExhausted => _text.OutOfTime,
        SelectOutcome.Unavailable => _text.Unavailable,
        SelectOutcome.LoadFailed => _text.LoadFailed,
        _ => null,
    };
}
