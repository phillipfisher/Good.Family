namespace Good.Family.Client.Views;

/// <summary>A blocking explanation with one or two ways forward.</summary>
public partial class NoticeView : ContentView
{
    public NoticeView(string title, string body, params (string Text, Func<Task> Action)[] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        InitializeComponent();
        TitleLabel.Text = title;
        BodyLabel.Text = body;
        for (var i = 0; i < actions.Length; i++)
        {
            var (text, action) = actions[i];
            var button = new Button { Text = text, Style = (Style)Resources[i == 0 ? "FamilyPrimary" : "FamilySecondary"] };
            button.Clicked += async (_, _) =>
            {
                Actions.IsEnabled = false;
                try
                {
                    await action();
                }
                finally
                {
                    Actions.IsEnabled = true;
                }
            };
            Actions.Children.Add(button);
        }

        Loaded += (_, _) => SemanticScreenReader.Default.Announce(title);
    }
}
