## Ideas / next steps

- [ ] Install SF Pro (Apple's San Francisco font) to activate the new app-wide font stack —
      it cannot be bundled with the app for licensing reasons; until installed the app
      falls back to Segoe UI Variable. Get it from https://developer.apple.com/fonts/

## Done (player chrome overhaul)
- [x] NetEase-style player controls: title above a thin full-width seek bar, elapsed-time
      bubble that follows the thumb, total duration at the right, roomy translucent gradients.
      (No NuGet library provides this chrome for WinUI/LibVLC — MediaTransportControls only
      works with Windows' MediaPlayer — so it is custom XAML.)
- [x] Shuffle toggle (player + mini bar): when the current file ends, a random other file of
      the same kind from the same folder plays. Loop wins over shuffle when both are on.
- [x] Player top bar replaced: faded gradient with chevron-down (close/minimize), large title
      and filename subtitle; the player now covers the whole window including the old
      "CMVideo" title row (caption buttons still drawn by the OS on top).
- [x] Fullscreen no longer does the strange animation (no layout changes during the toggle —
      the player already fills the window; only the presenter switches).
- [x] App-wide font stack: SF Pro Display/Text when installed, Segoe UI Variable fallback.

## Done (mini music player)
- [x] Music files no longer open the full player: a mini player bar (seek strip, album art,
      title/artist, transport, loop, volume, time, stop) docks at the bottom while the
      library stays usable.
- [x] Clicking the mini player's album art opens a full now-playing view (enlarged art,
      track details, playback controls) with a minimize button (or Esc) back to the mini bar.
- [x] Fixed: switching from a video to a music file no longer leaves the video's last frame
      visible (the now-playing layer is opaque and the surface is hidden in mini mode).
- [x] Crash log written to %TEMP%\cmvideo-crash.log on unhandled XAML exceptions.

## Done (main window overhaul)
- [x] Sidebar navigation (All media / Videos / Music / Recent) with an Open folder footer item.
- [x] Recently played list backed by settings.json (newest first, capped at 50, survives restarts).
- [x] View options like Windows Media Player: small/medium/large icon grid and a details list
      (Name | Type | Size | Date modified), persisted across sessions.
- [x] Music section groups tracks into albums (album tag, folder-name fallback) with art tiles;
      clicking an album opens its track list (# | Title | Length | Artist | Size).
- [x] Album/track art from embedded tag pictures or Folder.jpg / AlbumArt.jpg / {AlbumName}.jpg.
- [x] Folder scans are recursive and skip unreadable directories.

## Done (library sorting)
- [x] Sort the library by name (default), file size, date modified, or type — ascending or
      descending — via a Sort flyout in the toolbar.
- [x] Sort setting persists across sessions in %AppData%\CMVideo\settings.json
      (SettingsService + AppSettings; extend AppSettings to persist more things later).

