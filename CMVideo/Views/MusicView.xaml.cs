using System;
using CMVideo.Models;
using CMVideo.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CMVideo.Views
{
    public sealed partial class MusicView : UserControl
    {
        public MusicViewModel ViewModel { get; } = new();

        /// <summary>Raised with the file path when the user clicks a track.</summary>
        public event EventHandler<string>? MediaSelected;

        public MusicView()
        {
            InitializeComponent();

            // The view model clears its search text on library reloads; keep the box in sync.
            ViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ViewModel.SearchText) && AlbumSearchBox.Text != ViewModel.SearchText)
                    AlbumSearchBox.Text = ViewModel.SearchText;
            };
        }

        /// <summary>Leaves the track list when navigating away so the section reopens on the album grid.</summary>
        public void CloseAlbum() => ViewModel.SelectedAlbum = null;

        private void AlbumSearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                ViewModel.SearchText = sender.Text;
        }

        private void AlbumGrid_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is AlbumItem album)
                ViewModel.SelectedAlbum = album;
        }

        private void BackToAlbums_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.SelectedAlbum = null;
        }

        private void TrackList_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is VideoFileItem item)
                MediaSelected?.Invoke(this, item.FilePath);
        }
    }
}
