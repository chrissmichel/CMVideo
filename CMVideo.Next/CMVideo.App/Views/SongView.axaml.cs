using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class SongView : UserControl
{
    private const int ShortBiography = 5; // lines

    public SongView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitWindow();
        Top.SizeChanged += (_, _) => FitCover();
        // Whether the text is cut short depends on the window, so ask the text itself.
        BiographyText.LayoutUpdated += (_, _) => MoreButton.IsVisible = BiographyText.MaxLines == 0 || BiographyText.TextLayout.TextLines.Any(l => l.HasCollapsed);
    }

    private NowPlayingViewModel? Page => DataContext as NowPlayingViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Page is not { } page) return;
        FitWindow();
        page.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(page.SongLook) && page.SongLook is not null)
            {
                FitWindow();
                FitCover();
                Motions.Show(Side, 200);
            }
            if (change.PropertyName != nameof(page.Track)) return;
            Motions.Show(Titles, 280, rise: 10);
            ShowBiography(whole: false);
        };
    }

    private bool ShowsArtwork => Page?.ShowsArtwork == true;

    /// <summary>The artwork is shown whole. Above the landscape the cover may lose a little at the sides.</summary>
    private void FitCover()
    {
        CoverButton.Width = Math.Min(Top.Bounds.Height, Top.Bounds.Width * (ShowsArtwork ? 0.55 : 0.45));
        CoverButton.Height = ShowsArtwork ? CoverButton.Width : double.NaN;
        CoverButton.VerticalAlignment = ShowsArtwork ? VerticalAlignment.Top : VerticalAlignment.Stretch;
    }

    private void FitWindow()
    {
        bool artwork = ShowsArtwork, isWide = Bounds.Width >= 1120, isTall = Bounds.Height >= 640;
        Hills.IsVisible = !artwork;
        Hills.Height = isTall ? 256 : Bounds.Height >= 480 ? 190 : 110; // a small window needs the room for the text
        TitleText.FontSize = Math.Clamp(Bounds.Width / 19, 40, Bounds.Height < 560 ? 48 : 76);

        (TitleText.TextWrapping, TitleText.MaxLines) = artwork && isTall ? (Avalonia.Media.TextWrapping.Wrap, 2) : (Avalonia.Media.TextWrapping.NoWrap, 1);

        // The songs that follow: beside the text, or below it next to the artwork, where the lyrics need the room.
        NextSongs.IsVisible = artwork ? isTall && Page?.Lyrics.IsOpen != true : isWide;
        (NextSongs.Width, NextSongs.Margin) = artwork ? (double.NaN, new Thickness(0, 24, 0, 0)) : (250, new Thickness(48, 0, 0, 0));
        Place(NextSongs, row: artwork ? 1 : 0, column: artwork ? 0 : 1, columns: artwork ? 2 : 1);

        // The choice of look: above the title, beside it, or in a small window beside the tabs.
        if (artwork && isWide && isTall) Place(LookChoice, row: 0, column: 0, columns: 2);
        else Place(LookChoice, row: isWide && !artwork ? 1 : 2, column: isWide && !artwork ? 1 : 0, columns: isWide && !artwork ? 1 : 2);
        LookChoice.Margin = Grid.GetRow(LookChoice) switch { 0 => new Thickness(0, 6, 0, 12), 1 => new Thickness(32, 6, 0, 0), _ => new Thickness(0, 18, 0, 0) };
    }

    private static void Place(Control control, int row, int column, int columns)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, columns);
    }

    private void Tabs_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Page is not { } page) return;
        page.Lyrics.IsOpen = Tabs.SelectedItem == LyricsTab;
        FitWindow();
        Motions.Show(page.Lyrics.IsOpen ? LyricsPanel : ArtistPanel, 150);
    }

    public void ShowLyrics() => Tabs.SelectedItem = LyricsTab;

    private void More_Click(object? sender, RoutedEventArgs e) => ShowBiography(whole: BiographyText.MaxLines > 0);

    private void ShowBiography(bool whole)
    {
        BiographyText.MaxLines = whole ? 0 : ShortBiography;
        MoreText.Text = whole ? "Show less" : "Read the rest";
        BiographyScroll.Offset = default;
    }

    private void Next_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TrackRow row }) Page?.PlayUpcoming(row);
    }

    private async void Cover_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window) await window.OpenAlbumAsync(null, CoverButton);
    }

    private async void Source_Click(object? sender, RoutedEventArgs e)
    {
        if (Page?.SourceUrl is { } url && TopLevel.GetTopLevel(this) is { } top) await top.Launcher.LaunchUriAsync(new Uri(url));
    }
}
