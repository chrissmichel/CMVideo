using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CMVideo.App.ViewModels;

/// <summary>A few words above the player that say what just happened, and may offer to take it back.</summary>
public sealed partial class NoteViewModel : ObservableObject
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(2.5), WithUndo = TimeSpan.FromSeconds(7);
    private readonly DispatcherTimer _timer;
    private Action? _undo;

    [ObservableProperty] private string _text = "";
    [ObservableProperty] private bool _isShown;
    [ObservableProperty] private bool _canUndo;

    public NoteViewModel()
    {
        _timer = new DispatcherTimer();
        _timer.Tick += (_, _) => Hide();
    }

    /// <summary>A note that lasts stays until another takes its place.</summary>
    public void Show(string text, Action? undo = null, bool lasts = false)
    {
        (Text, _undo, CanUndo) = (text, undo, undo is not null);
        _timer.Stop();
        _timer.Interval = undo is null ? Short : WithUndo;
        if (!lasts) _timer.Start();
        IsShown = true;
    }

    public void Hide()
    {
        _timer.Stop();
        IsShown = false;
    }

    [RelayCommand]
    private void Undo()
    {
        Hide();
        _undo?.Invoke();
        _undo = null;
    }
}
