# CMVideo Structure

WinUI 3 (Windows App SDK) media player built on LibVLCSharp. Runs unpackaged with a
self-contained Windows App SDK runtime; `dotnet build` / `dotnet run` work without Visual Studio.

```
CMVideo/
├── App.xaml(.cs)                      WinUI Application; LibVLC Core.Initialize(); CLI arg handling
│                                      (CMVideo.exe <file> plays it, CMVideo.exe <folder> opens library)
├── app.manifest                       DPI awareness (PerMonitorV2)
├── Common/
│   └── ObservableObject.cs            Minimal INotifyPropertyChanged base
├── Models/
│   ├── VideoFileItem.cs               Media file model (name, size, date, type, thumbnail) plus
│   │                                  audio tags read at scan time (album, artist, title, track #, duration)
│   ├── AlbumItem.cs                   Group of audio tracks sharing an album (art, artist, year)
│   └── AppSettings.cs                 Persisted user settings (sort, view mode, thumbnail size,
│                                      recently played list)
├── Services/
│   ├── MediaLibraryStore.cs           Shared library: recursive folder scan (skips unreadable dirs),
│   │                                  TagLib tag reads for audio, raises LoadStarted/Changed
│   ├── SettingsService.cs             Loads/saves AppSettings as JSON (%AppData%\CMVideo\settings.json);
│   │                                  SettingsService.Current is the app-wide shared instance
│   ├── ThumbnailService.cs            Disk-cached thumbnails (%AppData%\CMVideo\Thumbnails);
│   │                                  audio art: {AlbumName}.jpg → Folder/AlbumArt/cover.jpg → embedded tag art
│   └── LibVLCThumbnailExtractor.cs    Frame capture via LibVLC video callbacks (shared static LibVLC)
├── ViewModels/
│   ├── LibraryViewModel.cs            File sections (All media / Videos / Recent): section filter over the
│   │                                  store, search, sort, view options, pagination, throttled thumbnails
│   ├── MusicViewModel.cs              Albums grouped by album tag (folder-name fallback), album art,
│   │                                  album search, drill-in track list
│   └── PlayerViewModel.cs             Owns LibVLC + MediaPlayer; event-driven state (no polling timer);
│                                      VLC events marshaled via DispatcherQueue; blocking calls on thread pool
└── Views/
    ├── MainWindow.xaml(.cs)           NavigationView shell (All media / Videos / Music / Recent + Open
    │                                  folder footer), custom title bar, recent tracking, fullscreen, keys
    ├── LibraryView.xaml(.cs)          File grid (small/medium/large cards) or details list, View + Sort
    │                                  flyouts, search, pagination bar
    ├── MusicView.xaml(.cs)            Album-art grid → album header + track list (# | Title | Length |
    │                                  Artist | Size), album search
    ├── MiniPlayerBar.xaml(.cs)        Docked bottom bar for music (seek strip, art, track info,
    │                                  transport, loop/volume/time/stop); art click opens now playing
    └── PlayerView.xaml(.cs)           LibVLCSharp WinUI VideoView + auto-hiding overlays: faded top
                                       bar (chevron, title + filename, drag strip) and a NetEase-style
                                       bottom bar (title over a thin seek bar, elapsed-time bubble that
                                       follows the thumb, shuffle/loop, transport, volume, fullscreen);
                                       for music an opaque now-playing layer covers the video surface
```

## Key invariants

- `MainWindow` owns the single `MediaLibraryStore`; `LibraryViewModel` and `MusicViewModel`
  consume it via `SetStore` and re-derive their contents on its `Changed` event.
- `SettingsService.Current` is the one shared `AppSettings` instance — never call
  `SettingsService.Load()` a second time or concurrent saves will clobber each other.
- The Recent section is built from `AppSettings.RecentFiles` (full paths, newest first,
  capped at 50), so it works even before a library folder is opened; missing files are skipped.
- `PlayerViewModel.Initialize` is called exactly once, from `VideoView.Initialized`, with the
  swap chain options the VideoView provides. The LibVLC engine lives for the app's lifetime.
- `PlayerView` stays `Visibility=Visible` permanently (MainWindow toggles only opacity and
  hit-testing via `SetPlayerSurfaceVisible`). Collapsing it would prevent `VideoView.Initialized`
  from firing at startup, and music must be able to play without the player ever being shown.
- The player spans all RootGrid rows, covering the app title bar; the OS still draws the caption
  buttons on top. While the player is up, `SetTitleBar(Player.DragRegion)` hands window dragging
  to the empty strip in the player's top overlay (and back to `AppTitleBar` on exit). Fullscreen
  therefore changes no layout — only the presenter — which keeps the transition smooth.
- Shuffle: `PlayerViewModel.IsShuffling` + `ShuffleNextRequested` (raised on track end instead of
  `PlaybackEnded`); `MainWindow.PlayRandomSibling` picks a random same-kind file from the playing
  file's folder. Loop wins over shuffle when both are on.
- App-wide font: `AppFontFamily`/`ContentControlThemeFontFamily` in App.xaml is a fallback stack
  ("SF Pro Display, ..., Segoe UI") — SF Pro is used automatically once installed, Segoe otherwise.
- Player chrome is driven by `MainWindow`'s `PlayerMode` state machine: `None` / `Video`
  (full-window player) / `MusicMini` (library + `MiniPlayerBar`) / `MusicFull` (now-playing view).
  Music never shows the video surface — the now-playing layer is opaque, which is also what
  prevents a stale last-video-frame from showing when switching video → music.
- LibVLC callbacks arrive on VLC threads: never touch bindable state there (marshal via
  `DispatcherQueue`), and never call back into LibVLC from inside a callback
  (`Stop`/`Play` run on the thread pool, serialized by `_vlcLock`).
- `PlayerView.Play` queues the file if the VideoView hasn't initialized yet (`_pendingFile`).
- Keyboard shortcuts (Space, ←/→, F, Esc) are handled centrally in `MainWindow` via
  `PreviewKeyDown` and only when the player is visible.
- Grid card size is driven by `ItemsWrapGrid.ItemWidth/ItemHeight` (XAML defaults = medium;
  code-behind adjusts on view-option changes) — card templates must not hard-code widths.
