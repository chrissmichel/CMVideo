# CMVideo

This is my music and video player for Windows. I like the look of the old Windows Media Player and how fast
MusicBee feels, so I'm making something with a bit of both.

**It's still in progress.** The music side works, the video side is pretty basic, and things change a lot.

![The library, in the colors of the album that is playing](docs/library.png)

<img src="docs/album.png" width="49%" alt="An album with its songs"> <img src="docs/now-playing.png" width="49%" alt="Now Playing, with the song drawn as a landscape">

## What it does

- The whole app takes its colors from the album you're playing
- Every song gets its own landscape, and you drag the sun to move through it
- Artist bios and lyrics
- A queue, and a mini player that stays on top
- Loop just one part of a song
- Light and dark mode, plus [skins you can make yourself](docs/skins.md)
- Plays videos too

## Still to do

- A real page for videos (right now it's just a list)
- Media keys
- Sleep timer and playback speed
- A download, so you don't have to build it

## Running it

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

    dotnet run --project CMVideo.App -c Release

## Credits

I couldn't have made this without these:

- [Avalonia](https://avaloniaui.net) for the interface, with [SkiaSharp](https://github.com/mono/SkiaSharp) for the drawing (MIT)
- [NAudio](https://github.com/naudio/NAudio) for playing music (MIT)
- [LibVLC and LibVLCSharp](https://code.videolan.org/videolan/LibVLCSharp) by VideoLAN for playing videos (LGPL 2.1)
- [TagLib#](https://github.com/mono/taglib-sharp) for reading song info (LGPL 2.1)
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) and [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/) (MIT)
- [xUnit](https://xunit.net) for the tests (Apache 2.0)
- [Zen Kaku Gothic New](https://github.com/googlefonts/zen-kakugothic), the font (OFL 1.1)

Artist info comes from [MusicBrainz](https://musicbrainz.org), [TheAudioDB](https://www.theaudiodb.com) and
[Wikipedia](https://www.wikipedia.org), and lyrics from [LRCLIB](https://lrclib.net).

## Note
**Claude was used to rewrite the xaml from the old WinUI iteration of the app when moving this to Avalonia.**

## License

[GPLv3](LICENSE.txt)
