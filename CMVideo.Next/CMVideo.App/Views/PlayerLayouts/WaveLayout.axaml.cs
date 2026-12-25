using Avalonia.Controls;
using Avalonia.Interactivity;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views.PlayerLayouts;

public sealed partial class WaveLayout : UserControl
{
    private const double Roomy = 960, LeastTitle = 120;
    private PlayerViewModel? _player;

    public WaveLayout() => InitializeComponent();

    /// <summary>In a narrow window the name of the song matters more than the two times beside the graph.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        bool isTight = e.NewSize.Width < Roomy;
        PositionPart.MaxWidth = DurationPart.MaxWidth = isTight ? 0 : double.PositiveInfinity;
        Row.ColumnDefinitions[2].MinWidth = isTight ? LeastTitle : 0;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_player is not null) _player.CurrentTrackChanged -= RaiseTitle;
        _player = DataContext as PlayerViewModel;
        if (_player is not null) _player.CurrentTrackChanged += RaiseTitle;
    }

    private void RaiseTitle() => Motions.Show(Titles, 280, rise: 10);

    private async void Cover_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window) await window.OpenAlbumAsync(null, CoverButton);
    }
}
