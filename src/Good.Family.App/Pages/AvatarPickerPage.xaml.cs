using Good.Family.App.Services;
using Good.Family.Client.Views;
using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class AvatarPickerPage : ContentPage
{
    private readonly AvatarRef _current;
    private readonly Action<AvatarRef, byte[]?> _chosen;

    public AvatarPickerPage(AvatarRef current, Action<AvatarRef, byte[]?> chosen)
    {
        ArgumentNullException.ThrowIfNull(current);
        _current = current;
        _chosen = chosen;
        InitializeComponent();
        foreach (var avatar in AvatarCatalog.All)
        {
            var selected = current.Kind == AvatarKind.Illustration && current.AssetId == avatar.Id;
            var picture = new AvatarView { Size = 96 };
            _ = picture.ShowAsync(new AvatarRef(AvatarKind.Illustration, avatar.Id), () => Task.FromResult<byte[]?>(null));
            var button = new Button { Padding = 0, WidthRequest = 96, HeightRequest = 96, BackgroundColor = Colors.Transparent, CornerRadius = 48, BorderWidth = selected ? 4 : 0, AutomationId = "avatar-" + avatar.Id };
            button.SetDynamicResource(Button.BorderColorProperty, "FamilyAccent");
            SemanticProperties.SetDescription(button, selected ? $"{avatar.Name}, selected" : avatar.Name);
            button.Clicked += async (_, _) =>
            {
                _chosen(new AvatarRef(AvatarKind.Illustration, avatar.Id), null);
                await Navigation.PopModalAsync();
            };
            Gallery.Children.Add(new Grid { Margin = 4, Children = { picture, button } });
        }
    }

    private async void OnCancel(object? sender, EventArgs e) => await Navigation.PopModalAsync();

    private async void OnPhoto(object? sender, EventArgs e) => await this.TryAsync(async () =>
    {
        var picked = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 });
        if (picked is not { Count: > 0 })
        {
            return;
        }

        await using var stream = await picked[0].OpenReadAsync();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        var bitmap = await Task.Run(() => PhotoNormalizer.Decode(memory.ToArray()));
        if (bitmap is null)
        {
            await DisplayAlertAsync("That picture can't be used", "Choose a JPEG, PNG, HEIC or WebP photo.", "OK");
            return;
        }

        await Navigation.PushModalAsync(new CropPage(bitmap, async photo =>
        {
            // The illustration ID stays behind the photo as its fallback.
            _chosen(new AvatarRef(AvatarKind.Photo, AvatarCatalog.Resolve(_current.AssetId)), photo);
            await Navigation.PopModalAsync();
            await Navigation.PopModalAsync();
        }));
    });
}
