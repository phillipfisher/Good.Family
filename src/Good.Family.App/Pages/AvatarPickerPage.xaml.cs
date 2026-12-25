using Good.Family.App.Services;
using Good.Family.Client.Views;
using Good.Family.Core;

namespace Good.Family.App.Pages;

public partial class AvatarPickerPage : ContentPage
{
    private readonly AvatarRef _current;
    private readonly Action<AvatarRef, byte[]?> _chosen;
    private bool _closing;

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
            SemanticProperties.SetDescription(button, selected ? Labels.Format(AppResources.A11ySelected, avatar.Name) : avatar.Name);
            button.Clicked += async (_, _) =>
            {
                if (_closing)
                {
                    return; // A second tap would also close the editor underneath and lose its edits.
                }

                _closing = true;
                _chosen(new AvatarRef(AvatarKind.Illustration, avatar.Id), null);
                await Navigation.PopModalAsync();
            };
            Gallery.Children.Add(new Grid { Margin = 4, Children = { picture, button } });
        }
    }

    private async void OnCancel(object? sender, EventArgs e)
    {
        if (!_closing)
        {
            _closing = true;
            await Navigation.PopModalAsync();
        }
    }

    private async void OnPhoto(object? sender, EventArgs e) => await this.TryAsync(async () =>
    {
        var picked = await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 });
        if (picked is not { Count: > 0 })
        {
            return;
        }

        using var memory = new MemoryStream();
        try
        {
            await using var stream = await picked[0].OpenReadAsync();
            await stream.CopyToAsync(memory);
        }
        finally
        {
            TemporaryFiles.Forget(picked[0]);
        }

        var bitmap = await Task.Run(() => PhotoNormalizer.Decode(memory.ToArray()));
        if (bitmap is null)
        {
            await DisplayAlertAsync(AppResources.PictureUnusable, AppResources.PictureUnusableHint, AppResources.Ok);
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
