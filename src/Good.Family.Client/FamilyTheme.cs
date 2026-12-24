namespace Good.Family.Client;

public sealed record FamilyPalette(Color Background, Color Surface, Color Text, Color MutedText, Color Accent, Color OnAccent, Color Outline, Color Danger);

/// <summary>Colors, font and corner radius of the shared screens. Behavior stays the same in every theme.</summary>
public sealed record FamilyTheme(FamilyPalette Light, FamilyPalette Dark)
{
    // MAUI keeps only a weak reference to this handler, so without the field it would be collected and stop working.
    private EventHandler<AppThemeChangedEventArgs>? _follow;

    public string? FontFamily { get; init; }

    public double CornerRadius { get; init; } = 18;

    public static FamilyTheme Default { get; } = new(
        new FamilyPalette(
            Color.FromArgb("#FAF7F0"), Color.FromArgb("#FFFFFF"), Color.FromArgb("#26302B"), Color.FromArgb("#5A665F"),
            Color.FromArgb("#24694A"), Colors.White, Color.FromArgb("#D9D5C9"), Color.FromArgb("#A3342B")),
        new FamilyPalette(
            Color.FromArgb("#161B18"), Color.FromArgb("#222925"), Color.FromArgb("#F1F4F0"), Color.FromArgb("#B3BFB7"),
            Color.FromArgb("#8FD3AE"), Color.FromArgb("#0E2A1C"), Color.FromArgb("#3C4741"), Color.FromArgb("#FFB4AB")));

    /// <summary>Publishes the theme as dynamic resources and keeps following the system light/dark setting.</summary>
    public void Apply(Application application)
    {
        ArgumentNullException.ThrowIfNull(application);
        Publish(application.Resources, application.RequestedTheme);
        _follow = (_, e) => Publish(application.Resources, e.RequestedTheme);
        application.RequestedThemeChanged += _follow;
    }

    internal void Publish(ResourceDictionary target, AppTheme theme)
    {
        var p = theme == AppTheme.Dark ? Dark : Light;
        target["FamilyBackground"] = p.Background;
        target["FamilySurface"] = p.Surface;
        target["FamilyText"] = p.Text;
        target["FamilyMuted"] = p.MutedText;
        target["FamilyAccent"] = p.Accent;
        target["FamilyOnAccent"] = p.OnAccent;
        target["FamilyOutline"] = p.Outline;
        target["FamilyDanger"] = p.Danger;
        target["FamilyFont"] = FontFamily ?? string.Empty;
        target["FamilyCorner"] = (int)CornerRadius;
        target["FamilyShape"] = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = CornerRadius };
    }
}
