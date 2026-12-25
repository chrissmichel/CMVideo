using Avalonia.Controls;
using Avalonia.Interactivity;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class LandscapeView : UserControl
{
    private const int ShortBiography = 5; // lines

    public LandscapeView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitWindow();
        Top.SizeChanged += (_, _) => CoverButton.Width = Math.Min(Top.Bounds.Height, Top.Bounds.Width * 0.45);
    }

    private NowPlayingViewModel? Page => DataContext as NowPlayingViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Page is not { } page) return;
        page.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName != nameof(page.Track)) return;
            Motions.Show(Titles, 280, rise: 10);
            ShowBiography(whole: false);
        };
    }

    private void FitWindow()
    {
        Hills.Height = Bounds.Height < 640 ? 190 : 256;
        TitleText.FontSize = Math.Clamp(Bounds.Width / 19, 40, Bounds.Height < 560 ? 48 : 76);
        NextSongs.IsVisible = Bounds.Width >= 1120;
    }

    private void Tabs_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Page is not { } page) return;
        page.Lyrics.IsOpen = Tabs.SelectedItem == LyricsTab;
        Motions.Show(page.Lyrics.IsOpen ? LyricsPanel : ArtistPanel, 150);
    }

    private void More_Click(object? sender, RoutedEventArgs e) => ShowBiography(whole: BiographyText.MaxLines > 0);

    private void ShowBiography(bool whole)
    {
        BiographyText.MaxLines = whole ? 0 : ShortBiography;
        MoreText.Text = whole ? "Show less" : "Read the rest";
        BiographyScroll.Offset = default;
    }

    private void Next_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: TrackRow row }) Page?.PlayNext(row);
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
