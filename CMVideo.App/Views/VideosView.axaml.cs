using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CMVideo.App.ViewModels;
using CMVideo.Core.Library;

namespace CMVideo.App.Views;

public sealed partial class VideosView : UserControl
{
    public VideosView() => InitializeComponent();

    private void List_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (VideoList.SelectedItem is VideoFile video && DataContext is MainViewModel main) main.PlayVideo(video);
    }

    private void Surface_DoubleTapped(object? sender, TappedEventArgs e) => ToggleFullScreen();
    private void FullScreen_Click(object? sender, RoutedEventArgs e) => ToggleFullScreen();
    private void ToggleFullScreen() => (TopLevel.GetTopLevel(this) as MainWindow)?.ToggleFullScreen();
}
