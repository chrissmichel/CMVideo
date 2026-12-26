using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.VisualTree;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

public sealed partial class LibraryView : UserControl
{
    /// <summary>Headings stand among the rows of the left column, but clicking them does nothing.</summary>
    public static readonly IValueConverter RowCursor = new FuncValueConverter<bool, Cursor>(isHeading => new Cursor(isHeading ? StandardCursorType.Arrow : StandardCursorType.Hand));

    private ListBox? _lastSelected;
    private Point _pointer;
    private Anchor? _anchor;

    public LibraryView()
    {
        InitializeComponent();
        PointerMoved += (_, e) => _pointer = e.GetPosition(Zoom);
        Zoom.Stepping += () => _anchor ??= FindAnchor();
        Zoom.Stepped += () =>
        {
            // The sidebar grows more slowly than the rest, leaving the room to the music.
            Columns.ColumnDefinitions[0].Width = new GridLength(Math.Clamp(290 / Zoom.Current, 160, 216));
            KeepAnchorInPlace();
        };
        Zoom.Settled += () => _anchor = null;
        AlbumList.SizeChanged += (_, _) => FitCovers();
    }

    /// <summary>The album under the pointer when zooming began, and how far down it the pointer was.</summary>
    private sealed record Anchor(int Index, double Fraction, Point Place);

    private Anchor? FindAnchor()
    {
        if (AlbumList.Scroll is not { Offset.Y: > 1 }) return null; // at the top: stay at the top
        var place = _pointer.X > 0 && _pointer.Y > 0 ? _pointer : new Point(Zoom.Bounds.Width / 2, Zoom.Bounds.Height / 3);
        double y = Zoom.TranslatePoint(place, AlbumList)?.Y ?? 0;
        foreach (var container in AlbumList.GetRealizedContainers())
        {
            double top = container.TranslatePoint(default, AlbumList)?.Y ?? double.MaxValue;
            if (y >= top && y < top + container.Bounds.Height)
                return new Anchor(AlbumList.IndexFromContainer(container), (y - top) / container.Bounds.Height, place);
        }
        return null;
    }

    private void KeepAnchorInPlace()
    {
        if (_anchor is not { } anchor || AlbumList.Scroll is not { } scroll || AlbumList.ContainerFromIndex(anchor.Index) is not { } container) return;
        double wanted = Zoom.TranslatePoint(anchor.Place, AlbumList)?.Y ?? 0;
        double actual = (container.TranslatePoint(default, AlbumList)?.Y ?? 0) + anchor.Fraction * container.Bounds.Height;
        scroll.Offset = new Vector(scroll.Offset.X, Math.Max(0, scroll.Offset.Y + actual - wanted));
    }

    /// <summary>The cover of this album, if it is on screen now.</summary>
    public Control? FindCover(AlbumRow album) => 
        AlbumList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.DataContext == album && b.Classes.Contains("cover") && b.IsEffectivelyVisible);

    private async void Cover_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AlbumRow album } cover && TopLevel.GetTopLevel(this) is MainWindow window) await window.OpenAlbumAsync(album, cover);
    }

    /// <summary>As many covers beside each other as keeps them about the same size.</summary>
    private void FitCovers()
    {
        const double wanted = 236;
        if (DataContext is LibraryViewModel library && AlbumList.Bounds.Width > 0) library.CoverColumns = Math.Max(2, (int)Math.Round((AlbumList.Bounds.Width - 8) / wanted));
    }

    private void Heading_PointerPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

    /// <summary>Right and left open and close a folder, as in File Explorer.</summary>
    private void Side_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right) || DataContext is not LibraryViewModel { SelectedSidebarItem: { HasFolders: true } folder } library || folder.IsOpen == (e.Key == Key.Right)) return;
        library.ToggleFolderCommand.Execute(folder);
        e.Handled = true;
    }

    private void Sort_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => (TopLevel.GetTopLevel(this) as MainWindow)?.Menus.OpenSorting(SortButton);

    private async void AddFolder_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window) await window.PickFolderAsync();
    }

    private void Tracks_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        // Each album has its own list. Clearing the previous one makes them act like a single list.
        e.Handled = true;
        if (sender is not ListBox { SelectedItem: not null } list) return;
        if (_lastSelected is not null && _lastSelected != list) _lastSelected.SelectedItem = null;
        _lastSelected = list;
    }

    private void Tracks_DoubleTapped(object? sender, TappedEventArgs e) => PlaySelected(sender);

    private void PlaySelected(object? sender)
    {
        if (sender is ListBox { SelectedItem: TrackRow row } && DataContext is LibraryViewModel library)
            library.Play(row);
    }
}
