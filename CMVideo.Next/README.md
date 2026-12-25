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
player, `@number` and `@numberInk` for the number shown while dragging, `@menu` and `@menuLine` for
right-click menus.

## Keyboard

Every shortcut can be changed in Settings, and the right-click menus show the current ones. They start as:
Enter: play. Alt+N: play next. Alt+Q: add to queue. Alt+S: shuffle. Alt+A: open album. Alt+L: lyrics.
Ctrl+C: copy title and artist. Alt+E: show in File Explorer. Space: play or pause. Ctrl+Left / Ctrl+Right:
previous or next. Ctrl+Up / Ctrl+Down, or the wheel over the player: volume. Ctrl+F: search. F11: full screen.
Ctrl+L: loop a part of the song. The first press sets where it starts, the second where it ends, the third turns it off.
Ctrl+Q: queue. Ctrl+Shift+M: mini player, and back. In the queue, Alt+Up / Alt+Down move the selected song and Delete removes it.

To add an action, add it to `Services/Shortcuts.cs` and do its work in `Views/Menus.cs` or `MainWindow`.

## Looping a part

The repeat-sign button in the player does the same as Ctrl+L, and a right click on the track sets a point
where it was clicked. The two marks can be dragged. The loop ends when another song starts.

## Queue and mini player

The queue shows the songs you added, then the rest of what you started. Drag a song to move it, also from one
group to the other. Removing and clearing can be undone.

The mini player takes the place of the window. Drag it by the cover, and double-click the cover to go back. Made
low enough, it turns into a strip. It remembers its place and size, and the pin decides whether it stays on top.

## Licenses

The code is under the GNU GPL, version 3. The typeface, Zen Kaku Gothic New, is under the SIL Open
Font License (`CMVideo.App/Assets/Fonts/OFL.txt`).
