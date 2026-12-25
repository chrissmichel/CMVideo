# CMVideo.Next (prototype)

A music and video player for Windows in the spirit of Windows Media Player and MusicBee,
built with C#, .NET 10 and Avalonia.

    dotnet run --project CMVideo.App -c Release
    dotnet run --project CMVideo.Tests

## Where things are

| Folder | What it does |
|---|---|
| `CMVideo.Core/Library` | Finds media files, reads tags, stores the library in SQLite |
| `CMVideo.Core/Playback` | The play queue: next, previous, shuffle, repeat |
| `CMVideo.Core/Artists` | Artist biographies (MusicBrainz, TheAudioDB, Wikipedia), saved after the first lookup |
| `CMVideo.App/Playback` | Makes the sound (NAudio) and the video pictures (LibVLC) |
| `CMVideo.App/Visuals` | Visualizations, as small graphics-card programs |
| `CMVideo.App/Skinning`, `Skins` | Loads and applies skins |
| `CMVideo.App/ViewModels`, `Views` | One pair per page, plus the player bar |
| `CMVideo.App/Services` | Settings, covers, and `AppServices`, which creates everything |
| `CMVideo.Tests` | Rules, playback, and the real window drawn off-screen |

Two rules keep it tidy: `CMVideo.Core` never refers to the user interface, and views never
touch the database, files or players directly.

## Making a skin

The library and the player have separate skins, and any two can be combined. Pick them under
**Settings > Appearance**, where a button also opens your own skins folder.

1. Copy a file from `CMVideo.App/Skins/Library` or `CMVideo.App/Skins/Player` into the folder of
   the same name in your skins folder (`%LocalAppData%\CMVideo.Next\Skins`).
2. Change its `name`. It appears in the list right away, and every save shows up in the running app.

Anything a skin leaves out comes from Aero (library) or Aero Orb (player). A player skin also
chooses an arrangement of the controls with `layout`: `Orb` or `Strip`. New arrangements go in
`Views/PlayerLayouts`.

## Keyboard

Space: play or pause. Ctrl+Left / Ctrl+Right: previous or next. Ctrl+wheel, Ctrl+Plus, Ctrl+Minus: zoom.
Ctrl+0: reset zoom. F11: full screen. Ctrl+comma: settings. Enter: play the selected song.
