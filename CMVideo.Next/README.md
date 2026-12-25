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

Copy `CMVideo.App/Skins/Midnight` to `%LocalAppData%\CMVideo.Next\Skins\MySkin`, change the
`name` in `skin.json`, and restart. After that, every save shows up in the running app.
Anything a skin leaves out comes from Aero.

## Keyboard

Space: play or pause. Ctrl+Left / Ctrl+Right: previous or next. F11: full screen. Enter: play the selected song.
