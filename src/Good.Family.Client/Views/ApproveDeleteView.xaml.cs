namespace Good.Family.Client.Views;

/// <summary>The Family PIN allows one delete or reset. Nothing stays unlocked afterwards.</summary>
public partial class ApproveDeleteView : ContentView
{
    /// <param name="client">The running client.</param>
    /// <param name="text">Shared texts.</param>
    /// <param name="action">What will happen, in the player's words, for example "Delete Sunflower".</param>
    public ApproveDeleteView(FamilyClient client, FamilyStrings text, string action)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(text);
        InitializeComponent();
        TitleLabel.Text = text.AskParent;
        ActionLabel.Text = action;
        ExplanationLabel.Text = text.ApproveDeleteExplanation;
        // Not a semantic description: on Android MAUI appends the typed text to it, which would read the PIN aloud.
        PinEntry.Placeholder = text.FamilyPin;
        SubmitButton.Text = text.AllowOnce;
        BackButton.Text = text.Back;
        var countdown = new RetryCountdown(this, () => client.PinRetryDelay(null), text, SubmitButton, ErrorLabel);
        Loaded += (_, _) => countdown.Start(null);
        BackButton.Clicked += (_, _) => Finished?.Invoke(this, false);
        SubmitButton.Clicked += async (_, _) => await SubmitAsync();
        PinEntry.Completed += async (_, _) => await SubmitAsync();

        async Task SubmitAsync()
        {
            if (!SubmitButton.IsEnabled || string.IsNullOrEmpty(PinEntry.Text))
            {
                return;
            }

            SubmitButton.IsEnabled = false;
            var pin = PinEntry.Text;
            PinEntry.Text = string.Empty;
            var result = await client.RequestDeleteWithPinAsync(pin);
            SubmitButton.IsEnabled = true;
            switch (result.Outcome)
            {
                case DeleteOutcome.Allowed:
                    Finished?.Invoke(this, true);
                    break;
                case DeleteOutcome.WrongPin or DeleteOutcome.RetryLater:
                    countdown.Start(text.WrongPin);
                    break;
                case DeleteOutcome.NoFamilyPin:
                    ErrorLabel.Text = text.NoFamilyPinForDelete;
                    break;
                default:
                    ErrorLabel.Text = text.DeleteUnavailable;
                    break;
            }
        }
    }

    /// <summary>True when a parent allowed the action, false when it was cancelled.</summary>
    public event EventHandler<bool>? Finished;
}
