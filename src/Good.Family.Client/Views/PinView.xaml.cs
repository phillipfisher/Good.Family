using Good.Family.Core;

namespace Good.Family.Client.Views;

/// <summary>Masked profile PIN entry with the fixed retry countdown.</summary>
public partial class PinView : ContentView
{
    private readonly RetryCountdown _countdown;

    public PinView(FamilyClient client, FamilyStrings text, ProfileSummary profile)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(profile);
        InitializeComponent();
        TitleLabel.Text = FamilyStrings.Text(text.EnterPinFormat, profile.Name);
        // Not a semantic description: on Android MAUI appends the typed text to it, which would read the PIN aloud.
        PinEntry.Placeholder = text.Pin;
        SubmitButton.Text = text.Continue;
        BackButton.Text = text.SwitchPlayer;
        _countdown = new RetryCountdown(this, () => client.PinRetryDelay(profile.Id), text, SubmitButton, ErrorLabel);
        _ = Avatar.ShowAsync(profile.Avatar, () => client.GetPhotoAsync(profile.Id));
        BackButton.Clicked += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);
        SubmitButton.Clicked += async (_, _) => await SubmitAsync();
        PinEntry.Completed += async (_, _) => await SubmitAsync();
        Loaded += (_, _) =>
        {
            _countdown.Start(null);
            PinEntry.Focus();
        };

        async Task SubmitAsync()
        {
            if (!SubmitButton.IsEnabled || string.IsNullOrEmpty(PinEntry.Text))
            {
                return;
            }

            SubmitButton.IsEnabled = false;
            var pin = PinEntry.Text;
            PinEntry.Text = string.Empty;
            var result = await client.SelectWithPinAsync(profile.Id, pin);
            switch (result.Outcome)
            {
                case SelectOutcome.WrongPin or SelectOutcome.RetryLater:
                    _countdown.Start(text.WrongPin);
                    PinEntry.Focus();
                    break;
                default:
                    SubmitButton.IsEnabled = true;
                    Finished?.Invoke(this, result.Outcome);
                    break;
            }
        }
    }

    public event EventHandler<SelectOutcome>? Finished;

    public event EventHandler? Cancelled;
}

/// <summary>Disables a submit button and shows the seconds left. The delay itself lives in the client.</summary>
internal sealed class RetryCountdown(View owner, Func<TimeSpan> remaining, FamilyStrings text, Button submit, Label message)
{
    private IDispatcherTimer? _timer;

    public void Start(string? error)
    {
        if (error is not null)
        {
            SemanticScreenReader.Default.Announce(error);
        }

        _timer ??= Create(error);
        Tick(error);
        if (remaining() > TimeSpan.Zero)
        {
            _timer.Start();
        }
    }

    private IDispatcherTimer Create(string? error)
    {
        var timer = owner.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(200);
        timer.Tick += (_, _) => Tick(error);
        owner.Unloaded += (_, _) => timer.Stop();
        return timer;
    }

    private void Tick(string? error)
    {
        var left = remaining();
        var waiting = left > TimeSpan.Zero;
        submit.IsEnabled = !waiting;
        message.Text = waiting
            ? $"{error ?? text.WrongPin} {FamilyStrings.Text(text.RetryFormat, FamilyStrings.Text(text.Seconds, (int)Math.Ceiling(left.TotalSeconds)))}"
            : string.Empty;
        if (!waiting)
        {
            _timer?.Stop();
        }
    }
}
