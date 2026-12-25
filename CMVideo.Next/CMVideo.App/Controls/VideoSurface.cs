using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CMVideo.App.Playback;

namespace CMVideo.App.Controls;

/// <summary>Shows the current video picture, scaled to fit, on black.</summary>
public sealed class VideoSurface : Control
{
    public static readonly StyledProperty<VideoPlayer?> PlayerProperty =
        AvaloniaProperty.Register<VideoSurface, VideoPlayer?>(nameof(Player));

    public VideoPlayer? Player { get => GetValue(PlayerProperty); set => SetValue(PlayerProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != PlayerProperty) return;
        if (change.GetOldValue<VideoPlayer?>() is { } old) old.FrameChanged -= InvalidateVisual;
        if (change.GetNewValue<VideoPlayer?>() is { } player) player.FrameChanged += InvalidateVisual;
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Black, area);
        if (Player?.Frame is not { } frame) return;
        double scale = Math.Min(area.Width / frame.Size.Width, area.Height / frame.Size.Height);
        context.DrawImage(frame, new Rect(frame.Size), area.CenterRect(new Rect(frame.Size * scale)));
    }
}
