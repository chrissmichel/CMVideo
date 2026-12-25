using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is SettingsViewModel settings)
            settings.PropertyChanged += (_, change) =>
            {
                if (change.PropertyName != nameof(settings.Section)) return;
                Scroll.Offset = default;
                Motions.Show(SectionPage, 150);
            };
    }

    private async void OpenSkinFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel settings && TopLevel.GetTopLevel(this) is { } top)
            await top.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(settings.Main.UserSkinFolder));
    }

    private async void AddFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window) await window.PickFolderAsync();
        (DataContext as SettingsViewModel)?.ShowFolders();
    }
}
