# Making a skin

The library and the player have separate skins, and any two can be combined. Pick them under
**Settings > Appearance**, where a button also opens your own skins folder.

1. Copy a file from `CMVideo.App/Skins/Library` or `CMVideo.App/Skins/Player` into the folder of
   the same name in your skins folder (`%LocalAppData%\CMVideo\Skins`).
2. Change its `name`. It appears in the list right away, and every save shows up in the running app.

Anything a skin leaves out comes from Album (library) or Album Wave (player). A player skin also
chooses an arrangement of the controls with `layout`: `Wave`, `Orb` or `Strip`. New arrangements
go in `Views/PlayerLayouts`.

Instead of a fixed color, a skin can name one that follows the album being played: `@ground`,
`@light`, `@quiet`, `@played` and `@ink` for the page, `@bar`, `@barInk` and `@barQuiet` for the
player, `@number` and `@numberInk` for the number shown while dragging, `@menu` and `@menuLine` for
right-click menus.
