using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class SongView : UserControl
{
    private const int ShortBiography = 5; // lines
    private const double RoomForBoth = 380; // for the biography with at least three songs below it

    public SongView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitWindow();
        Top.SizeChanged += (_, _) => FitCover();
        Body.SizeChanged += (_, _) => FitWindow();
        Titles.SizeChanged += (_, _) => FitTitle();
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
            FitTitle();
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
        Hills.Height = Math.Clamp(Bounds.Height * 0.28, 110, 256); // a small window needs the room for the text
        (TitleText.TextWrapping, TitleText.MaxLines) = artwork && isTall ? (TextWrapping.Wrap, 2) : (TextWrapping.NoWrap, 1);
        FitTitle();

        // The songs that follow: beside the text, or below it next to the artwork, where the lyrics need the room.
        NextSongs.IsVisible = artwork ? isTall && Body.Bounds.Height >= RoomForBoth && Page?.Lyrics.IsOpen != true : isWide;
        bool beside = NextSongs.IsVisible && !artwork, below = NextSongs.IsVisible && artwork;
        (Body.ColumnDefinitions[1].Width, Body.ColumnDefinitions[1].MaxWidth) = (new GridLength(beside ? 2 : 0, GridUnitType.Star), 440);
        (Body.RowDefinitions[1].Height, Body.RowDefinitions[1].MaxHeight) = (new GridLength(below ? 1 : 0, GridUnitType.Star), 270); // six songs
        NextSongs.Margin = artwork ? new Thickness(0, 24, 0, 0) : new Thickness(48, 0, 0, 0);
        NextSongs.VerticalAlignment = artwork ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        Place(NextSongs, row: artwork ? 1 : 0, column: artwork ? 0 : 1, columns: artwork ? 2 : 1);

        // The choice of look: above the title, beside it, or in a small window beside the tabs.
        if (artwork && isWide && isTall) Place(LookChoice, row: 0, column: 0, columns: 2);
        else Place(LookChoice, row: isWide && !artwork ? 1 : 2, column: isWide && !artwork ? 1 : 0, columns: isWide && !artwork ? 1 : 2);
        LookChoice.Margin = Grid.GetRow(LookChoice) switch { 0 => new Thickness(0, 6, 0, 12), 1 => new Thickness(32, 6, 0, 0), _ => new Thickness(0, 18, 0, 0) };
    }

    /// <summary>As large as the window allows, and smaller for a title that would not fit.</summary>
    private void FitTitle()
    {
        double largest = Math.Clamp(Bounds.Width / 19, 40, Bounds.Height < 560 ? 48 : 76);
        using var line = new TextLayout(Page?.Track?.Title ?? "", new Typeface(TitleText.FontFamily, TitleText.FontStyle, TitleText.FontWeight), largest, null);
        TitleText.FontSize = Math.Max(40, Math.Floor(largest * Math.Min(1, Titles.Bounds.Width / Math.Max(1, line.Width))));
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
