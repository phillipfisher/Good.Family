using Good.Family.Core;

namespace Good.Family.Client.Views;

/// <summary>Family PIN plus one choice makes one extension. Nothing stays unlocked afterwards.</summary>
public partial class ExtendTimeView : ContentView
{
    public ExtendTimeView(FamilyClient client, FamilyStrings text, ProfileSummary profile)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(profile);
        InitializeComponent();
        TitleLabel.Text = FamilyStrings.Text(text.AddTimeTitleFormat, profile.Name);
        ExplanationLabel.Text = text.AddTimeExplanation;
        // Not a semantic description: on Android MAUI appends the typed text to it, which would read the PIN aloud.
        PinEntry.Placeholder = text.FamilyPin;
        SubmitButton.Text = text.AddTime;
        BackButton.Text = text.Back;
        var countdown = new RetryCountdown(this, () => client.PinRetryDelay(null), text, SubmitButton, ErrorLabel);
        Loaded += (_, _) => countdown.Start(null);

        var grant = TimeGrant.Choices[1];
        foreach (var choice in TimeGrant.Choices)
        {
            var option = new RadioButton
            {
                Content = choice.Minutes is { } m ? FamilyStrings.Text(text.MinutesFormat, m) : text.UnlimitedToday,
                GroupName = "extra-time",
                IsChecked = choice == grant,
                Margin = new Thickness(6, 2),
            };
            option.SetDynamicResource(RadioButton.TextColorProperty, "FamilyText");
            option.CheckedChanged += (_, e) => grant = e.Value ? choice : grant;
            Choices.Children.Add(option);
        }

        BackButton.Clicked += (_, _) => Finished?.Invoke(this, null);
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
            var result = await client.ExtendTimeAsync(profile.Id, pin, grant);
            SubmitButton.IsEnabled = true;
            switch (result.Outcome)
            {
                case ExtendOutcome.Granted:
                    Finished?.Invoke(this, result.Remaining is { } left ? FamilyStrings.Text(text.TimeAddedFormat, text.Duration(left)) : text.TimeAddedUnlimited);
                    break;
                case ExtendOutcome.WrongPin or ExtendOutcome.RetryLater:
                    countdown.Start(text.WrongPin);
                    break;
                case ExtendOutcome.NoFamilyPin:
                    ErrorLabel.Text = text.NoFamilyPin;
                    break;
                case ExtendOutcome.Blocked:
                    ErrorLabel.Text = text.Blocked;
                    break;
                case ExtendOutcome.Unavailable:
                    ErrorLabel.Text = text.Unavailable;
                    break;
                default:
                    ErrorLabel.Text = text.StoreFailedTitle;
                    break;
            }
        }
    }

    /// <summary>Raised with a confirmation message, or null when nothing was changed.</summary>
    public event EventHandler<string?>? Finished;
}
