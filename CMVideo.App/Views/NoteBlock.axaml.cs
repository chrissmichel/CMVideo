using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CMVideo.App.Motion;
using CMVideo.App.ViewModels;

namespace CMVideo.App.Views;

/// <summary>The words of a NoteViewModel. They come up from below and go back the same way.</summary>
public sealed partial class NoteBlock : UserControl
{
    private readonly Tween _move;
    private NoteViewModel? _note;
    private double _shown, _from;

    public NoteBlock()
    {
        InitializeComponent();
        _move = new Tween(this, t => Pose(_from + ((_note?.IsShown == true ? 1 : 0) - _from) * t));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(DataContext as NoteViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Watch(null); // the note outlives the windows that show it
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (TopLevel.GetTopLevel(this) is not null) Watch(DataContext as NoteViewModel);
    }

    private void Watch(NoteViewModel? note)
    {
        if (_note is not null) _note.PropertyChanged -= OnChanged;
        _note = note;
        if (note is not null) note.PropertyChanged += OnChanged;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NoteViewModel.IsShown) || _note is not { } note) return;
        _from = _shown;
        IsVisible = true;
        _move.Start(note.IsShown ? 200 : 140, Motions.Out, done: () => IsVisible = note.IsShown);
    }

    private void Pose(double shown)
    {
        _shown = Opacity = shown;
        RenderTransform = shown < 1 && !Motions.IsCalm ? new TranslateTransform(0, 10 * (1 - shown)) : null;
    }
}
