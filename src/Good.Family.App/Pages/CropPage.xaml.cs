using Good.Family.App.Services;
using SkiaSharp;
using SkiaSharp.Views.Maui;

namespace Good.Family.App.Pages;

/// <summary>Square crop: the picture moves under a fixed circle, exactly as the avatar will look.</summary>
public partial class CropPage : ContentPage
{
    private readonly SKBitmap _photo;
    private readonly SKImage _image;
    private readonly Func<byte[], Task> _confirmed;
    private SKPoint _center;
    private SKPoint _panStart;
    private float _viewSide = 1;
    private bool _closing;

    public CropPage(SKBitmap photo, Func<byte[], Task> confirmed)
    {
        ArgumentNullException.ThrowIfNull(photo);
        _photo = photo;
        _image = SKImage.FromBitmap(photo);
        _confirmed = confirmed;
        _center = new SKPoint(photo.Width / 2f, photo.Height / 2f);
        InitializeComponent();
    }

    private float Side => Math.Min(_photo.Width, _photo.Height) / (float)ZoomSlider.Value;

    private SKRect Square
    {
        get
        {
            var half = Side / 2;
            _center.X = Math.Clamp(_center.X, half, _photo.Width - half);
            _center.Y = Math.Clamp(_center.Y, half, _photo.Height - half);
            return new SKRect(_center.X - half, _center.Y - half, _center.X + half, _center.Y + half);
        }
    }

    private void OnPaint(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        var side = Math.Min(e.Info.Width, e.Info.Height);
        _viewSide = (float)(side / (e.Info.Width / Canvas.Width));
        var target = SKRect.Create((e.Info.Width - side) / 2f, (e.Info.Height - side) / 2f, side, side);
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
        using (var faded = new SKPaint { Color = SKColors.White.WithAlpha(70) })
        {
            canvas.DrawImage(_image, Square, target, sampling, faded);
        }

        using var circle = new SKPath();
        circle.AddCircle(target.MidX, target.MidY, side / 2f);
        canvas.ClipPath(circle, antialias: true);
        canvas.DrawImage(_image, Square, target, sampling);
    }

    private void OnPan(object? sender, PanUpdatedEventArgs e)
    {
        if (e.StatusType == GestureStatus.Started)
        {
            _panStart = _center;
        }
        else if (e.StatusType == GestureStatus.Running)
        {
            var scale = Side / _viewSide;
            _center = new SKPoint(_panStart.X - ((float)e.TotalX * scale), _panStart.Y - ((float)e.TotalY * scale));
            Canvas.InvalidateSurface();
        }
    }

    private void OnPinch(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (e.Status == GestureStatus.Running)
        {
            ZoomSlider.Value = Math.Clamp(ZoomSlider.Value * e.Scale, 1, 4);
        }
    }

    private void OnZoom(object? sender, ValueChangedEventArgs e) => Canvas?.InvalidateSurface();

    private async void OnConfirm(object? sender, EventArgs e)
    {
        if (_closing)
        {
            return; // Confirming closes two pages; a second tap would close the editor as well.
        }

        _closing = true;
        var square = Square;
        var bytes = await Task.Run(() => PhotoNormalizer.Crop(_photo, square));
        await _confirmed(bytes);
    }

    private async void OnCancel(object? sender, EventArgs e)
    {
        if (!_closing)
        {
            _closing = true;
            await Navigation.PopModalAsync();
        }
    }
}
