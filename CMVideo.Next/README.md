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
| `CMVideo.Core/Lyrics` | Lyrics: a file beside the song, its tags, then LRCLIB and TheAudioDB |
| `CMVideo.App/Playback` | Makes the sound (NAudio) and the video pictures (LibVLC), and measures how loud each song is over time |
| `CMVideo.App/Visuals` | Visualizations, as small graphics-card programs, and the shape of the landscape |
| `CMVideo.App/Controls` | The graphs, sliders and lists that are drawn by hand |
| `CMVideo.App/Motion` | The few speeds and curves that everything moves with |
| `CMVideo.App/Skinning`, `Skins` | Loads skins, and finds the colors of an album from its cover |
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

Anything a skin leaves out comes from Album (library) or Album Wave (player). A player skin also
chooses an arrangement of the controls with `layout`: `Wave`, `Orb` or `Strip`. New arrangements
go in `Views/PlayerLayouts`.

Instead of a fixed color, a skin can name one that follows the album being played: `@ground`,
`@light`, `@quiet`, `@played` and `@ink` for the page, `@bar`, `@barInk` and `@barQuiet` for the
player, `@number` and `@numberInk` for the number shown while dragging.

## Keyboard

Space: play or pause. Ctrl+Left / Ctrl+Right: previous or next. Ctrl+wheel, Ctrl+Plus, Ctrl+Minus: zoom.
Ctrl+0: reset zoom. Ctrl+F: search. Ctrl+M: mute. F11: full screen. Ctrl+comma: settings.
Enter: play the selected song. Escape: back.

## Licenses

The code is under the GNU GPL, version 3. The typeface, Zen Kaku Gothic New, is under the SIL Open
Font License (`CMVideo.App/Assets/Fonts/OFL.txt`).
