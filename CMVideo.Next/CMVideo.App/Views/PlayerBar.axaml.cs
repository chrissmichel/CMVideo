using Avalonia.Controls;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class PlayerBar : UserControl
{
    public PlayerBar()
    {
        InitializeComponent();
        // Seek once, on release: seeking on every pixel of a drag would stutter the sound.
        Position.Chosen += seconds => Player?.SeekTo(seconds);
        VolumeBar.Dragging += volume => { if (Player is { } p) p.Volume = volume; };
    }

    private PlayerViewModel? Player => DataContext as PlayerViewModel;
}
