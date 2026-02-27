# CLAUDE.md

For this project, write in the Structure.md file that explains the whole project in plain language. Explain the technical architecture, the structure of the codebase and how the various parts are connected, the technologies used, why we made these technical decisions, and lessons I can learn from it (this should include the bugs we ran into and how we fixed them, potential pitfalls and how to avoid them in the future, new technologies used, how good engineers think and work, best practices, etc). It should be very engaging to read; don’t make it sound like boring technical documentation. Where appropriate, use analogies and anecdotes to make it more understandable and memorable.


## Commands

```bash
# Build
dotnet build CMVideo.sln

# Run
dotnet run --project CMVideo/CMVideo.csproj
```

No tests or linting are configured.

## Architecture

CMVideo is a WPF media player (.NET 8.0-windows) using LibVLCSharp. It has two main windows:

### MainWindow (library browser)
`Views/MainWindow.xaml.cs` — code-behind heavy, no ViewModel. Loads a folder, enumerates media files into `ObservableCollection<VideoFileItem>`, and displays them in a paginated `ListView` (50 items/page). Thumbnails are generated async with a `SemaphoreSlim(3)` throttle and cached on disk. Clicking an item opens a `PlayerWindow`.

### PlayerWindow → MediaControls → MediaPlayerViewModel (playback)
- `Views/PlayerWindow.xaml.cs` — owns fullscreen toggle state, keyboard shortcuts (Space/←/→/F/Esc), and delegates to `MediaControls` public methods.
- `Views/Controls/MediaControls.xaml.cs` — UserControl that owns the `LibVLC` and `MediaPlayer` instances. **LibVLC must be initialized inside the `VideoView.Loaded` event**, not in the constructor. Sets `DataContext` to `MediaPlayerViewModel` after init. Slider drag events are wired in code-behind because they cannot be bound directly in XAML.
- `ViewModels/MediaPlayerViewModel.cs` — the only true ViewModel. Has a `DispatcherTimer` at 100ms that updates `Position` and `Timestamp`. `MediaPlayer.EndReached` fires on a VLC thread and must always dispatch back to the UI thread via `Application.Current.Dispatcher.InvokeAsync`.

### Thumbnail pipeline
- `Services/ThumbnailService.cs` — dispatches to `LibVLCThumbnailExtractor` for video, TagLib for audio embedded art, or scans the folder for common art filenames (folder.jpg, cover.jpg, etc.). Cache key is an MD5 hash of the file path; cache lives at `%AppData%\CMVideo\Thumbnails\`.
- `Services/LibVLCThumbnailExtractor.cs` — uses a **static shared `LibVLC` instance** (lazy-initialized) to avoid expensive repeated initialization. Captures the first decoded frame via VLC's `SetVideoCallbacks` + memory-mapped file, then saves it as JPEG using ImageSharp.

### Model
`Models/VideoFileItem.cs` — implements `INotifyPropertyChanged`. Populated with path, filename, file size, and `MediaType` (Video/Audio/Unknown) on construction. `Thumbnail` and `IsLoadingThumbnail` are set asynchronously later.

## Key Packages

| Package | Purpose |
|---|---|
| LibVLCSharp 3.9.5 + LibVLCSharp.WPF | Playback and VideoView |
| VideoLAN.LibVLC.Windows 3.0.23 | Native VLC runtime |
| MaterialDesignThemes 5.3.0 | UI components (planned for removal) |
| TagLibSharp 2.3.0 | Audio metadata / embedded album art |
| SixLabors.ImageSharp 3.1.12 | Thumbnail frame encoding |

## Known Issues

- Video player crashes after a video ends when loop is off.
- Slider seeking sometimes doesn't work.
- UI uses MaterialDesign (planned to be replaced with a native WPF solution).
