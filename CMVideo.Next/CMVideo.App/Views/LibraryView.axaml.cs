using Avalonia.Controls;
using Avalonia.Input;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class LibraryView : UserControl
{
    private ListBox? _lastSelected;

    public LibraryView() => InitializeComponent();

    private void Tracks_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Each album has its own list. Clearing the previous one makes them act like a single list.
        if (sender is not ListBox { SelectedItem: not null } list) return;
        if (_lastSelected is not null && _lastSelected != list) _lastSelected.SelectedItem = null;
        _lastSelected = list;
        e.Handled = true;
    }

    private void Tracks_DoubleTapped(object? sender, TappedEventArgs e) => PlaySelected(sender);

    private void Tracks_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        PlaySelected(sender);
        e.Handled = true;
    }

    private void PlaySelected(object? sender)
    {
        if (sender is ListBox { SelectedItem: TrackRow row } && DataContext is LibraryViewModel library)
            library.Play(row);
    }
}
