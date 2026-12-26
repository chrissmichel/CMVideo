using CMVideo.Core.Artists;
using Microsoft.Data.Sqlite;

namespace CMVideo.Core.Library;

/// <summary>What is stored about a file, so an unchanged file never has to be read again.</summary>
public readonly record struct FileStamp(long SizeBytes, long ModifiedTicks);

/// <summary>A stamp from the database. HasAdded is false for songs saved before the app kept that date.</summary>
public readonly record struct SavedStamp(FileStamp Stamp, bool HasAdded);

/// <summary>
/// The SQLite file behind the app: the media library plus saved artist pages.
/// Every method opens its own pooled connection, so it can be called from any thread.
/// </summary>
public sealed class AppDatabase
{
    private readonly string _connectionString;

    public AppDatabase(string filePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = filePath }.ToString();

        using var db = Open();
        Execute(db, """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS tracks (
                path TEXT PRIMARY KEY, title TEXT NOT NULL, artist TEXT NOT NULL, album TEXT NOT NULL,
                genre TEXT NOT NULL, year INTEGER NOT NULL, disc INTEGER NOT NULL, number INTEGER NOT NULL,
                duration_ms INTEGER NOT NULL, size INTEGER NOT NULL, modified INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS videos (
                path TEXT PRIMARY KEY, title TEXT NOT NULL, size INTEGER NOT NULL, modified INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS artists (
                name TEXT PRIMARY KEY, biography TEXT, image_url TEXT, source_name TEXT, source_url TEXT,
                fetched INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS loudness (
                path TEXT PRIMARY KEY, size INTEGER NOT NULL, levels BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS lyrics (
                path TEXT PRIMARY KEY, size INTEGER NOT NULL, text TEXT, source_name TEXT, fetched INTEGER NOT NULL);
            """);
        if (!HasColumn(db, "tracks", "added")) Execute(db, "ALTER TABLE tracks ADD COLUMN added INTEGER NOT NULL DEFAULT 0");
    }

    public LibrarySnapshot LoadLibrary()
    {
        using var db = Open();
        var tracks = new List<Track>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT path,title,artist,album,genre,year,disc,number,duration_ms,size,added FROM tracks";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                tracks.Add(new Track
                {
                    Path = r.GetString(0), Title = NameRepair.Repair(r.GetString(1)), Artist = NameRepair.Repair(r.GetString(2)), Album = NameRepair.Repair(r.GetString(3)),
                    Genre = NameRepair.Repair(r.GetString(4)), Year = r.GetInt32(5), Disc = r.GetInt32(6), Number = r.GetInt32(7),
                    Duration = TimeSpan.FromMilliseconds(r.GetInt64(8)), SizeBytes = r.GetInt64(9),
                    Added = new DateTime(r.GetInt64(10), DateTimeKind.Utc)
                });
            }
        }

        var videos = new List<VideoFile>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT path,title,size FROM videos ORDER BY title COLLATE NOCASE";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                videos.Add(new VideoFile(r.GetString(0), r.GetString(1), r.GetInt64(2)));
        }

        return new LibrarySnapshot(tracks, videos);
    }

    public Dictionary<string, SavedStamp> LoadStamps()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT path,size,modified,added FROM tracks UNION ALL SELECT path,size,modified,1 FROM videos";
        var stamps = new Dictionary<string, SavedStamp>(StringComparer.OrdinalIgnoreCase);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            stamps[r.GetString(0)] = new SavedStamp(new FileStamp(r.GetInt64(1), r.GetInt64(2)), r.GetInt64(3) > 0);
        return stamps;
    }

    /// <summary>Saves one scan's changes as a single transaction: either all of it lands or none.</summary>
    public void ApplyScan(
        IEnumerable<(Track Track, long Modified)> tracks,
        IEnumerable<(VideoFile Video, long Modified)> videos,
        IEnumerable<string> removedPaths,
        IEnumerable<(string Path, DateTime Added)>? dates = null)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();

        foreach (var (t, modified) in tracks)
        {
            Execute(db, """
                INSERT OR REPLACE INTO tracks (path,title,artist,album,genre,year,disc,number,duration_ms,size,modified,added)
                VALUES ($path,$title,$artist,$album,$genre,$year,$disc,$number,$ms,$size,$mod,$added)
                """,
                ("$path", t.Path), ("$title", t.Title), ("$artist", t.Artist), ("$album", t.Album),
                ("$genre", t.Genre), ("$year", t.Year), ("$disc", t.Disc), ("$number", t.Number),
                ("$ms", (long)t.Duration.TotalMilliseconds), ("$size", t.SizeBytes), ("$mod", modified), ("$added", t.Added.Ticks));
        }

        foreach (var (v, modified) in videos)
        {
            Execute(db, "INSERT OR REPLACE INTO videos VALUES ($path,$title,$size,$mod)",
                ("$path", v.Path), ("$title", v.Title), ("$size", v.SizeBytes), ("$mod", modified));
        }

        foreach (string path in removedPaths)
            Execute(db, "DELETE FROM tracks WHERE path=$path; DELETE FROM videos WHERE path=$path; DELETE FROM loudness WHERE path=$path; DELETE FROM lyrics WHERE path=$path;", ("$path", path));

        foreach (var (path, added) in dates ?? [])
            Execute(db, "UPDATE tracks SET added=$added WHERE path=$path", ("$path", path), ("$added", added.Ticks));

        tx.Commit();
    }

    public (ArtistPage Page, DateTimeOffset Fetched)? LoadArtist(string name)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT biography,image_url,source_name,source_url,fetched FROM artists WHERE name=$name";
        cmd.Parameters.AddWithValue("$name", name);
        using var r = cmd.ExecuteReader();
        if (!r.Read())
            return null;

        string? Text(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return (new ArtistPage(name, Text(0), Text(1), Text(2), Text(3)),
            DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(4)));
    }

    public void SaveArtist(ArtistPage page, DateTimeOffset fetched)
    {
        using var db = Open();
        Execute(db, "INSERT OR REPLACE INTO artists VALUES ($name,$bio,$image,$source,$url,$fetched)",
            ("$name", page.Name), ("$bio", page.Biography), ("$image", page.ImageUrl),
            ("$source", page.SourceName), ("$url", page.SourceUrl), ("$fetched", fetched.ToUnixTimeSeconds()));
    }

    /// <summary>A song's saved levels, empty when it can't be measured, or null when it hasn't been yet.</summary>
    public byte[]? LoadLoudness(Track track)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT levels FROM loudness WHERE path=$path AND size=$size";
        cmd.Parameters.AddWithValue("$path", track.Path);
        cmd.Parameters.AddWithValue("$size", track.SizeBytes);
        return cmd.ExecuteScalar() as byte[];
    }

    public void SaveLoudness(Track track, byte[] levels)
    {
        using var db = Open();
        Execute(db, "INSERT OR REPLACE INTO loudness VALUES ($path,$size,$levels)",
            ("$path", track.Path), ("$size", track.SizeBytes), ("$levels", levels));
    }

    /// <summary>Lyrics found online earlier. Text is null when nothing was found then.</summary>
    public (string? Text, string? SourceName, DateTimeOffset Fetched)? LoadLyrics(Track track)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT text,source_name,fetched FROM lyrics WHERE path=$path AND size=$size";
        cmd.Parameters.AddWithValue("$path", track.Path);
        cmd.Parameters.AddWithValue("$size", track.SizeBytes);
        using var r = cmd.ExecuteReader();
        if (!r.Read())
            return null;
        return (r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(2)));
    }

    public void SaveLyrics(Track track, string? text, string? sourceName, DateTimeOffset fetched)
    {
        using var db = Open();
        Execute(db, "INSERT OR REPLACE INTO lyrics VALUES ($path,$size,$text,$source,$fetched)",
            ("$path", track.Path), ("$size", track.SizeBytes), ("$text", text), ("$source", sourceName), ("$fetched", fetched.ToUnixTimeSeconds()));
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connectionString);
        db.Open();
        return db;
    }

    private static bool HasColumn(SqliteConnection db, string table, string column)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info($table) WHERE name=$column";
        cmd.Parameters.AddWithValue("$table", table);
        cmd.Parameters.AddWithValue("$column", column);
        return (long)cmd.ExecuteScalar()! > 0;
    }

    private static void Execute(SqliteConnection db, string sql, params (string Name, object? Value)[] args)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
}
