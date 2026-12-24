using Good.Family.Core;
using Microsoft.Maui.Controls.Shapes;

namespace Good.Family.Client.Views;

/// <summary>Round avatar with an optional game-owned frame. A missing photo falls back to the illustration.</summary>
public sealed class AvatarView : ContentView
{
    private readonly Image _image = new() { Aspect = Aspect.AspectFill };
    private readonly Image _frame = new() { Aspect = Aspect.AspectFit, InputTransparent = true };
    private readonly Border _clip;
    private int _version;

    public AvatarView()
    {
        _clip = new Border { StrokeThickness = 0, Content = _image };
        Content = new Grid { Children = { _clip, _frame } };
        AutomationProperties.SetIsInAccessibleTree(_image, false);
        AutomationProperties.SetIsInAccessibleTree(_frame, false);
        Size = 96;
    }

    public double Size
    {
        get;
        set
        {
            field = value;
            WidthRequest = HeightRequest = value;
            _clip.WidthRequest = _clip.HeightRequest = value * 0.8; // The frame surrounds the picture.
            _clip.HorizontalOptions = _clip.VerticalOptions = LayoutOptions.Center;
            _clip.StrokeShape = new RoundRectangle { CornerRadius = value * 0.4 };
        }
    }

    /// <summary>Shows a profile. <paramref name="photo"/> is only called when the avatar is a photo.</summary>
    public async Task ShowAsync(AvatarRef avatar, Func<Task<byte[]?>> photo, AvatarFrame? frame = null)
    {
        ArgumentNullException.ThrowIfNull(avatar);
        ArgumentNullException.ThrowIfNull(photo);
        var version = ++_version;
        _frame.Source = frame?.Image;
        _image.Source = AvatarImages.Get(avatar.AssetId);
        if (avatar.Kind == AvatarKind.Photo && avatar.PhotoRevision > 0 && await photo() is { Length: > 0 } bytes && version == _version)
        {
            _image.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
        }
    }
}
