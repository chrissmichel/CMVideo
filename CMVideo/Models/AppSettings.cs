using System;
using System.Collections.Generic;

namespace CMVideo.Models
{
    public enum SortMode
    {
        Name,
        Size,
        Date,
        Type
    }

    public enum ViewMode
    {
        Grid,
        Details
    }

    public enum ThumbnailSize
    {
        Small,
        Medium,
        Large
    }

    public class RecentEntry
    {
        public string Path { get; set; } = string.Empty;
        public DateTime LastPlayed { get; set; }
    }

    /// <summary>
    /// User settings persisted to %AppData%\CMVideo\settings.json by SettingsService.
    /// </summary>
    public class AppSettings
    {
        public SortMode SortBy { get; set; } = SortMode.Name;
        public bool SortDescending { get; set; }
        public ViewMode ViewMode { get; set; } = ViewMode.Grid;
        public ThumbnailSize ThumbnailSize { get; set; } = ThumbnailSize.Medium;

        /// <summary>Recently played files, newest first, capped at 50 entries.</summary>
        public List<RecentEntry> RecentFiles { get; set; } = new();
    }
}
