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

Made with C#, Avalonia, NAudio and LibVLC. Licensed under the [GPLv3](LICENSE.txt).
