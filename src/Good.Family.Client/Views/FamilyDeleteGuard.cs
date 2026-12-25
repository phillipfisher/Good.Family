namespace Good.Family.Client.Views;

/// <summary>
/// Prevent In-Game Deletes for MAUI games: one call in front of every action that destroys progress.
/// Leave the game's delete and reset buttons visible and enabled; this asks for the Family PIN when it is needed.
/// </summary>
public sealed class FamilyDeleteGuard(FamilyClient client, FamilyStrings text, IFamilyAppLauncher launcher)
{
    private bool _asking;

    /// <summary>
    /// True when the game may go ahead with this one action, at once if the player is not restricted.
    /// Call it on the UI thread when the button is pressed, before the game's own confirmation.
    /// </summary>
    /// <param name="page">The page that shows the button.</param>
    /// <param name="action">What will happen, for example "Delete Sunflower" or "Reset level 12". It is shown to the parent.</param>
    public async Task<bool> AllowAsync(Page page, string action)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_asking)
        {
            return false; // A double tap must not open a second prompt.
        }

        _asking = true;
        try
        {
            var session = client.SessionNumber;
            var result = await client.RequestDeleteAsync();
            return result.Outcome == DeleteOutcome.Allowed
                || (result.Outcome != DeleteOutcome.Unavailable && await AskAsync(page, action, result.Outcome, session));
        }
        finally
        {
            _asking = false;
        }
    }

    private bool IsSame(int session) => client.State == FamilyClientState.Playing && client.SessionNumber == session;

    private async Task<bool> AskAsync(Page page, string action, DeleteOutcome need, int session)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        View content;
        if (need == DeleteOutcome.NeedsFamilyPin)
        {
            var view = new ApproveDeleteView(client, text, action);
            view.Finished += (_, allowed) => answer.TrySetResult(allowed);
            content = view;
        }
        else
        {
            (string, Func<Task>) back = (text.Back, () =>
            {
                answer.TrySetResult(false);
                return Task.CompletedTask;
            });
            content = need == DeleteOutcome.NoFamilyPin
                ? new NoticeView(text.AskParent, text.NoFamilyPinForDelete, back, (text.OpenFamily, () => launcher.OpenAsync()))
                : new NoticeView(text.StoreFailedTitle, text.DeleteUnavailable, back);
        }

        var dialog = new PromptPage(() => answer.TrySetResult(false)) { Content = content };

        // Play can end behind the prompt: auto-lock, a removed player, or a game blocked by a parent.
        void OnStateChanged(object? sender, EventArgs e)
        {
            if (!IsSame(session))
            {
                answer.TrySetResult(false);
            }
        }

        client.StateChanged += OnStateChanged;
        try
        {
            await using var pause = await client.SuspendCountingAsync();
            await page.Navigation.PushModalAsync(dialog);
            OnStateChanged(null, EventArgs.Empty);
            var allowed = await answer.Task;

            // When the session ended, the shell may already have replaced every page.
            if (dialog.Window is not null && page.Navigation.ModalStack.Contains(dialog))
            {
                await page.Navigation.PopModalAsync();
            }

            return allowed && IsSame(session);
        }
        finally
        {
            client.StateChanged -= OnStateChanged;
        }
    }

    private sealed class PromptPage : ContentPage
    {
        private readonly Action _cancel;

        public PromptPage(Action cancel)
        {
            _cancel = cancel;
            this.SetDynamicResource(BackgroundColorProperty, "FamilyBackground");
        }

        protected override bool OnBackButtonPressed()
        {
            _cancel();
            return true;
        }
    }
}
