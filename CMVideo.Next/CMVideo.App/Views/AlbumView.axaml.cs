using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

/// <summary>One album, its cover from edge to edge. See AlbumPageViewModel.</summary>
public sealed partial class AlbumView : UserControl
{
    private const double SongsNeed = 460;

    public AlbumView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitWindow();
    }

    /// <summary>The cover, which flies here from the page before.</summary>
    public Control Hero => HeroButton;

    /// <summary>Lets the words rise in one after the other.</summary>
    public void Enter()
    {
        int i = 0;
        foreach (var part in new Control[] { Heading, SongList, Position, Transport }) Motions.Show(part, 280, rise: 10, delay: 45 * i++);
    }

    private void FitWindow()
    {
        // Square when there is room. In a narrow window the songs come first and the cover loses its sides.
        HeroButton.Width = Math.Max(200, Math.Min(Bounds.Height, Bounds.Width - SongsNeed));
        TitleText.FontSize = Bounds.Height < 640 ? 32 : 46;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => (TopLevel.GetTopLevel(this) as MainWindow)?.CloseAlbum();
    private void Top_PointerPressed(object? sender, PointerPressedEventArgs e) => (TopLevel.GetTopLevel(this) as MainWindow)?.MoveWindow(e);
    private void Songs_DoubleTapped(object? sender, TappedEventArgs e) => PlaySelected();

    private void Songs_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        PlaySelected();
        e.Handled = true;
    }

    private void PlaySelected()
    {
        if (SongList.SelectedItem is TrackRow row && DataContext is AlbumPageViewModel page) page.Play(row);
    }
}
