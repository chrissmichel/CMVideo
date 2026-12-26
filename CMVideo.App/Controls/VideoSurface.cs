using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CMVideo.App.Playback;

namespace CMVideo.App.Controls;

/// <summary>Shows the current video picture, scaled to fit, on black.</summary>
public sealed class VideoSurface : Control
{
    public static readonly StyledProperty<VideoPlayer?> PlayerProperty =
        AvaloniaProperty.Register<VideoSurface, VideoPlayer?>(nameof(Player));

    private VideoPlayer? _watched;

    public VideoPlayer? Player { get => GetValue(PlayerProperty); set => SetValue(PlayerProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PlayerProperty && this.IsAttachedToVisualTree()) Watch(Player);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(Player);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Watch(null); // the player outlives the windows that show it
    }

    private void Watch(VideoPlayer? player)
    {
        if (_watched is not null) _watched.FrameChanged -= InvalidateVisual;
        _watched = player;
        if (player is not null) player.FrameChanged += InvalidateVisual;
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
