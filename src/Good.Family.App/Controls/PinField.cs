namespace Good.Family.App.Controls;

/// <summary>Masked by default with a reveal button. Blank means no PIN.</summary>
public sealed class PinField : ContentView
{
    private readonly Entry _entry = new()
    {
        IsPassword = true,
        Keyboard = Keyboard.Numeric,
        MaxLength = Good.Family.Core.PinRules.MaxLength,
        // Also the accessible name. A semantic description would make Android read the PIN aloud.
        Placeholder = AppResources.PinPlaceholder,
        IsSpellCheckEnabled = false,
        IsTextPredictionEnabled = false,
    };

    public PinField()
    {
        var reveal = new Button { Text = AppResources.Show, Style = (Style)Application.Current!.Resources["Link"], AutomationId = "reveal-pin" };
        reveal.Clicked += (_, _) =>
        {
            _entry.IsPassword = !_entry.IsPassword;
            reveal.Text = _entry.IsPassword ? AppResources.Show : AppResources.Hide;
        };
        _entry.AutomationId = "pin";
        _entry.TextChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        var grid = new Grid { ColumnSpacing = 8, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        grid.Add(_entry);
        grid.Add(reveal, 1);
        Content = grid;
    }

    public event EventHandler? Changed;

    public string? Pin
    {
        get => _entry.Text;
        set => _entry.Text = value ?? string.Empty;
    }
}
