namespace Good.Family.Client.Views;

/// <summary>Small dismissible notice. It never takes focus or pauses the game.</summary>
public partial class TimeWarningView : ContentView
{
    public TimeWarningView(FamilyStrings text, TimeSpan remaining)
    {
        ArgumentNullException.ThrowIfNull(text);
        InitializeComponent();
        MessageLabel.Text = FamilyStrings.Text(text.WarningFormat, text.Duration(remaining));
        DismissButton.Text = text.Dismiss;
        DismissButton.Clicked += (_, _) => Dismissed?.Invoke(this, EventArgs.Empty);
        Loaded += (_, _) => SemanticScreenReader.Default.Announce(MessageLabel.Text);
    }

    public event EventHandler? Dismissed;
}
