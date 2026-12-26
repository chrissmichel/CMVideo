using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class NowPlayingView : UserControl
{
    public NowPlayingView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not NowPlayingViewModel page) return;
        page.PropertyChanged += (_, change) =>
        {
            // Keep the song that is playing in sight. Posted, so the list has its new rows first.
            if (change.PropertyName is nameof(page.Track) or nameof(page.Queue))
                Dispatcher.UIThread.Post(() => ScrollToCurrent(page), DispatcherPriority.Background);
        };
    }

    private void ScrollToCurrent(NowPlayingViewModel page)
    {
        if (page.Queue.FirstOrDefault(r => r.IsCurrent) is { } row) QueueList.ScrollIntoView(row);
    }

    private void Queue_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (QueueList.SelectedItem is TrackRow row && DataContext is NowPlayingViewModel page)
            page.PlayQueueItem(row);
    }

    private async void Source_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is NowPlayingViewModel { SourceUrl: { } url } && TopLevel.GetTopLevel(this) is { } top)
            await top.Launcher.LaunchUriAsync(new Uri(url));
    }
}
