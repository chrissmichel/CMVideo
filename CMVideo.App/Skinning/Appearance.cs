using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using CMVideo.App.Motion;
using CMVideo.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CMVideo.App.Skinning;

/// <summary>
/// Decides which colors the live brushes show: those of the album or one fixed color, light or
/// dark, full or soft. Skins that don't use live colors are not affected by any of this.
/// </summary>
public sealed class Appearance : ObservableObject
{
    public const string FromAlbum = "The album", FromOneColor = "One color";

    private readonly AppSettings _settings;
    private readonly SkinPart _library;
    private AlbumColor _album;
    private AlbumColor? _viewed;
    private bool _browsing;

    public Appearance(AppSettings settings, SkinPart library)
    {
        (_settings, _library) = (settings, library);
        _album = settings.LastColor ?? AlbumColor.Fixed[0].Color;
        Motions.PreferCalm = settings.Calm;
        library.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SkinPart.Current)) Update(); };
        Update();
    }

    /// <summary>Where the fades are seen. Until this is set, colors change at once.</summary>
    public TopLevel? Window { get; set; }

    public IReadOnlyList<string> Sources { get; } = [FromAlbum, FromOneColor];
    public IReadOnlyList<string> OneColors { get; } = AlbumColor.Fixed.Select(c => c.Name).ToList();
    public IReadOnlyList<string> Brightnesses { get; } = ["Light", "Dark"];
    public IReadOnlyList<string> BrowsingStrengths { get; } = ["Soft", "Full"];
    public IReadOnlyList<string> Movements { get; } = ["Full", "Calm"];

    // A list briefly reports "nothing selected" while its page is built. That is never a choice.
    public string? Source { get => _settings.UseOneColor ? FromOneColor : FromAlbum; set { if (value is not null) { _settings.UseOneColor = value == FromOneColor; Changed(); } } }
    public string? OneColor { get => _settings.OneColor; set { if (value is not null) { _settings.OneColor = value; Changed(); } } }
    public string? Brightness { get => _settings.Dark ? "Dark" : "Light"; set { if (value is not null) { _settings.Dark = value == "Dark"; Changed(); } } }
    public string? BrowsingStrength { get => _settings.FullColorWhileBrowsing ? "Full" : "Soft"; set { if (value is not null) { _settings.FullColorWhileBrowsing = value == "Full"; Changed(); } } }

    public string? Movement
    {
        get => _settings.Calm ? "Calm" : "Full";
        set
        {
            if (value is null) return;
            Motions.PreferCalm = _settings.Calm = value == "Calm";
            OnPropertyChanged();
        }
    }

    public bool UsesOneColor => _settings.UseOneColor;
    public bool UsesAlbum => !_settings.UseOneColor;
    public bool IsLight => !_settings.Dark;

    /// <summary>Whether the library's skin takes part. If not, the settings for it would do nothing.</summary>
    public bool IsLive => _library.Current?.IsLive == true;

    /// <summary>The colors an album has with the current brightness.</summary>
    public ColorSet ColorsFor(AlbumColor album) => _settings.Dark ? album.Dark() : album.Bright();

    /// <summary>A song from this album started. Remembered, so the app opens in the colors it closed in.</summary>
    public void ShowAlbum(AlbumColor album)
    {
        _settings.LastColor = _album = album;
        Update();
    }

    /// <summary>The page changed. An album's own page always shows that album's colors.</summary>
    public void ShowPage(bool browsing, AlbumColor? viewed = null)
    {
        (_browsing, _viewed) = (browsing, viewed);
        Update();
    }

    private void Changed()
    {
        Update();
        OnPropertyChanged(string.Empty);
    }

    private void Update()
    {
        var one = AlbumColor.Fixed.FirstOrDefault(c => c.Name == _settings.OneColor).Color ?? AlbumColor.Fixed[0].Color;
        var color = _settings.UseOneColor ? one : _viewed ?? _album;
        LiveColors.MoveTo(_settings.Dark ? color.Dark() : _browsing && !_settings.FullColorWhileBrowsing ? color.Soft() : color.Bright(), Window);

        if (Application.Current is { } app && _library.Current is { } skin)
            app.RequestedThemeVariant = (skin.IsLive ? _settings.Dark : skin.IsDark) ? ThemeVariant.Dark : ThemeVariant.Light;
        OnPropertyChanged(nameof(IsLive));
    }
}
