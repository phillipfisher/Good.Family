using Good.Family.Core;

namespace Good.Family.Client.Views;

/// <summary>Every active player, including those who cannot play now. No profile can be edited here.</summary>
public partial class PickerView : ContentView
{
    private readonly FamilyClient _client;
    private readonly FamilyStrings _text;
    private readonly IFamilyAppLauncher _launcher;

    public PickerView(FamilyClient client, FamilyStrings text, IFamilyAppLauncher launcher)
    {
        _client = client;
        _text = text;
        _launcher = launcher;
        InitializeComponent();
        TitleLabel.Text = text.ChoosePlayer;
        FamilyButton.Text = text.OpenFamily;
        MissingLabel.Text = text.FamilyMissing;
        NobodyLabel.Text = text.NothingPlayable;
        FamilyButton.Clicked += async (_, _) => MissingLabel.IsVisible = !await _launcher.OpenAsync();
    }

    public event EventHandler<ProfileSummary>? Selected;

    public event EventHandler<ProfileSummary>? AddTimeRequested;

    public void ShowNotice(string? notice)
    {
        NoticeLabel.Text = notice;
        NoticeLabel.IsVisible = notice is not null;
        if (notice is not null)
        {
            SemanticScreenReader.Default.Announce(notice);
        }
    }

    public void Show(PickerModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Cards.Children.Clear();
        foreach (var card in model.Cards)
        {
            Cards.Children.Add(Build(card, model.CanExtendTime));
        }

        NobodyLabel.IsVisible = model.NothingPlayable;
    }

    private View Build(ProfileCard card, bool canExtend)
    {
        var p = card.Profile;
        var playable = p.Access == ProfileAccess.Allowed;
        var status = p.Access switch
        {
            ProfileAccess.Blocked => _text.Blocked,
            ProfileAccess.TimeExhausted => _text.OutOfTime,
            _ => p.Remaining is { } left ? FamilyStrings.Text(_text.TimeLeftFormat, _text.Duration(left)) : null,
        };

        var avatar = new AvatarView { Size = 104, HorizontalOptions = LayoutOptions.Center, Opacity = playable ? 1 : 0.45 };
        _ = avatar.ShowAsync(p.Avatar, () => _client.GetPhotoAsync(p.Id), card.Info.Frame);
        var stack = new VerticalStackLayout { Padding = 14, Spacing = 6, Children = { avatar, Text(p.HasPin ? $"🔒 {p.Name}" : p.Name, "FamilyBody", true) } };
        if (card.Info.Progress is { } progress)
        {
            stack.Children.Add(Text(progress, "FamilyNote"));
        }

        if (status is not null)
        {
            stack.Children.Add(Text(status, playable ? "FamilyNote" : "FamilyError"));
        }

        // A real button over the card gives keyboard focus, screen reader and touch behavior on every platform.
        var button = new Button { BackgroundColor = Colors.Transparent, IsEnabled = playable, CornerRadius = 18 };
        button.Clicked += (_, _) => Selected?.Invoke(this, p);
        var description = string.Join(", ", new[] { p.Name, p.HasPin ? _text.Protected : null, card.Info.Progress, status }.Where(s => s is not null));
        SemanticProperties.SetDescription(button, description);
        button.AutomationId = "player-" + p.Name;

        var outer = new VerticalStackLayout
        {
            Margin = 8,
            Spacing = 8,
            WidthRequest = 184,
            Children = { new Border { Style = (Style)Resources["FamilyCard"], Content = new Grid { Children = { stack, button } } } },
        };
        if (p.Access == ProfileAccess.TimeExhausted && canExtend)
        {
            var add = new Button { Text = _text.AddTime, Style = (Style)Resources["FamilySecondary"], AutomationId = "add-time-" + p.Name };
            SemanticProperties.SetDescription(add, $"{_text.AddTime}, {p.Name}");
            add.Clicked += (_, _) => AddTimeRequested?.Invoke(this, p);
            outer.Children.Add(add);
        }

        return outer;
    }

    private Label Text(string text, string style, bool bold = false)
    {
        var label = new Label { Text = text, Style = (Style)Resources[style], LineBreakMode = LineBreakMode.WordWrap };
        if (bold)
        {
            label.FontAttributes = FontAttributes.Bold;
        }

        AutomationProperties.SetIsInAccessibleTree(label, false);
        return label;
    }
}
