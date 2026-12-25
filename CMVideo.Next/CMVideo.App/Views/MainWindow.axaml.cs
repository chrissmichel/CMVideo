using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        TopBar.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) ToggleMaximized();
            else BeginMoveDrag(e);
        };
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
    }

    private MainViewModel? Main => DataContext as MainViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Main is { } main) PlayerBar.UseSkins(main.Skins.Player);
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || Main is not { } main) return;
        main.ZoomBy(e.Delta.Y);
        e.Handled = true;
    }

    /// <summary>Fills the screen with the current page and hides everything around it.</summary>
    public void ToggleFullScreen()
    {
        bool full = WindowState != WindowState.FullScreen;
        WindowState = full ? WindowState.FullScreen : WindowState.Normal;
        TopBar.IsVisible = PlayerBar.IsVisible = !full;
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (Main is not { } main) return;
        bool typing = e.Source is TextBox;
        switch (e.Key)
        {
            case Key.F11: ToggleFullScreen(); break;
            case Key.Escape when WindowState == WindowState.FullScreen: ToggleFullScreen(); break;
            case Key.Escape when main.IsSettings: main.ToggleSettingsCommand.Execute(null); break;
            case Key.OemComma when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ToggleSettingsCommand.Execute(null); break;
            case Key.OemPlus or Key.Add when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ZoomBy(1); break;
            case Key.OemMinus or Key.Subtract when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ZoomBy(-1); break;
            case Key.D0 or Key.NumPad0 when e.KeyModifiers.HasFlag(KeyModifiers.Control): main.ResetZoomCommand.Execute(null); break;
            case Key.Space when !typing: main.Player.PlayPauseCommand.Execute(null); break;
            case Key.Right when e.KeyModifiers == KeyModifiers.Control && !typing: main.Player.NextCommand.Execute(null); break;
            case Key.Left when e.KeyModifiers == KeyModifiers.Control && !typing: main.Player.PreviousCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }

    private void ToggleMaximized() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Minimize_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object? sender, RoutedEventArgs e) => ToggleMaximized();
    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    /// <summary>Asks for a folder and adds it to the library.</summary>
    public async Task PickFolderAsync()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose a folder of music or videos" });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path && Main is { } main)
            await main.AddFolderAsync(path);
    }
}
