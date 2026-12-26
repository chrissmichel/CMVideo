using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.ViewModels;

public enum SidebarKind { Heading, AllMusic, Folder, Artist, Genre }

/// <summary>One row of the left column. Folders can be opened to show the folders inside them.</summary>
public sealed partial class SidebarItem(SidebarKind kind, string label, string? path = null, int depth = 0) : ObservableObject
{
    public const string FoldersHeading = "Folders";

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private bool _hasFolders;

    public SidebarKind Kind => kind;
    public string Label => label;

    /// <summary>Folders only: where it is on disk.</summary>
    public string? Path => path;

    /// <summary>Folders only: 0 for the folders the user added, more for the ones inside.</summary>
    public int Depth => depth;

    public bool IsHeading => Kind == SidebarKind.Heading;
    public bool IsFolderHeading => IsHeading && Label == FoldersHeading;
    public bool IsFolder => Kind == SidebarKind.Folder;

    /// <summary>The folders' heading holds a button, so it can't be switched off like the others.</summary>
    public bool IsUsable => !IsHeading || IsFolderHeading;

    public Thickness Indent => new(IsFolder ? 4 + 16 * depth : 12, 0, 4, 0);

    /// <summary>Whether both stand for the same thing, also after the column was made anew.</summary>
    public bool Means(SidebarItem? other) => other is not null && kind == other.Kind && label == other.Label && path == other.Path;
}
