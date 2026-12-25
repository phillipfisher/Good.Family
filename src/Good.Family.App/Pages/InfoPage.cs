namespace Good.Family.App.Pages;

/// <summary>Read-only text built from localized sections. Works offline.</summary>
public sealed class InfoPage : ContentPage
{
    private InfoPage(string title, IEnumerable<(string? Heading, string Text)> sections)
    {
        Title = title;
        var stack = new VerticalStackLayout { Padding = 20, MaximumWidthRequest = 640, Spacing = 10 };
        foreach (var (heading, text) in sections)
        {
            if (heading is not null)
            {
                stack.Children.Add(new Label { Text = heading, Margin = new Thickness(0, 8, 0, 0), Style = (Style)Application.Current!.Resources["Heading"] });
            }

            stack.Children.Add(new Label { Text = text });
        }

        Content = new ScrollView { Content = stack };
    }

    public static InfoPage Privacy() => new(AppResources.Privacy,
    [
        (AppResources.PrivacyTitle1, AppResources.PrivacyText1),
        (AppResources.PrivacyTitle2, AppResources.PrivacyText2),
        (AppResources.PrivacyTitle3, AppResources.PrivacyText3),
        (AppResources.PrivacyTitle4, AppResources.PrivacyText4),
        (AppResources.PrivacyTitle5, AppResources.PrivacyText5),
    ]);

    public static InfoPage Licenses() => new(AppResources.Licenses,
    [
        (null, AppResources.LicenseText1),
        (null, AppResources.LicenseText2),
        (null, AppResources.LicenseText3),
        (null, AppResources.LicenseText4),
    ]);
}
