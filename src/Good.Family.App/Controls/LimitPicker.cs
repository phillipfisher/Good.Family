using Good.Family.App.Pages;

namespace Good.Family.App.Controls;

/// <summary>Optional daily limit: unlimited, presets, or an exact number of minutes.</summary>
public sealed class LimitPicker : ContentView
{
    private static readonly TimeSpan?[] Presets = [null, .. new[] { 0, 15, 30, 45, 60, 90, 120, 180, 240 }.Select(m => (TimeSpan?)TimeSpan.FromMinutes(m))];
    private readonly Picker _picker = new() { HorizontalOptions = LayoutOptions.Fill };
    private readonly Entry _minutes = new() { Keyboard = Keyboard.Numeric, MaxLength = 4, IsVisible = false, Placeholder = AppResources.MinutesPlaceholder, WidthRequest = 110 };

    public LimitPicker(string subject, string days, TimeSpan? value)
    {
        var label = Labels.Format(AppResources.A11yLimit, subject, days);
        foreach (var preset in Presets)
        {
            _picker.Items.Add(PageActions.Describe(preset));
        }

        _picker.Items.Add(AppResources.CustomLimit);
        var index = Array.IndexOf(Presets, value);
        _picker.SelectedIndex = index >= 0 ? index : Presets.Length;
        _minutes.IsVisible = index < 0;
        _minutes.Text = value is { } v ? ((int)v.TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        _picker.SelectedIndexChanged += (_, _) =>
        {
            _minutes.IsVisible = _picker.SelectedIndex == Presets.Length;
            Changed?.Invoke(this, EventArgs.Empty);
        };
        _minutes.TextChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        SemanticProperties.SetDescription(_picker, label);
        SemanticProperties.SetDescription(_minutes, Labels.Format(AppResources.A11yLimitMinutes, label));

        var grid = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = [new ColumnDefinition(new GridLength(96)), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };
        grid.Add(new Label { Text = days, VerticalOptions = LayoutOptions.Center });
        grid.Add(_picker, 1);
        grid.Add(_minutes, 2);
        Content = grid;
    }

    public event EventHandler? Changed;

    public TimeSpan? Read()
    {
        if (_picker.SelectedIndex != Presets.Length)
        {
            return _picker.SelectedIndex < 0 ? null : Presets[_picker.SelectedIndex];
        }

        return int.TryParse(_minutes.Text, out var minutes) && minutes is >= 0 and <= 1440
            ? TimeSpan.FromMinutes(minutes)
            : throw new ArgumentException(AppResources.CustomLimitRange);
    }
}
