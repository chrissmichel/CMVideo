using System;
using System.ComponentModel;
using CMVideo.Models;
using CMVideo.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CMVideo.Views
{
    public sealed partial class LibraryView : UserControl
    {
        public LibraryViewModel ViewModel { get; } = new();

        /// <summary>Raised with the file path when the user clicks a media card or details row.</summary>
        public event EventHandler<string>? MediaSelected;

        public LibraryView()
        {
            InitializeComponent();

            // Reflect the persisted sort settings in the flyout's radio items.
            var modeItem = ViewModel.SortBy switch
            {
                SortMode.Size => SortBySize,
                SortMode.Date => SortByDate,
                SortMode.Type => SortByType,
                _ => SortByName,
            };
            modeItem.IsChecked = true;

            if (ViewModel.SortDescending)
                SortDescendingItem.IsChecked = true;
            else
                SortAscendingItem.IsChecked = true;

            var viewItem = ViewModel.ViewMode == ViewMode.Details
                ? ViewDetails
                : ViewModel.ThumbnailSize switch
                {
                    ThumbnailSize.Small => ViewSmall,
                    ThumbnailSize.Large => ViewLarge,
                    _ => ViewMedium,
                };
            viewItem.IsChecked = true;

            // The view model clears its search text on section changes; keep the box in sync.
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModel.SearchText) && SearchBox.Text != ViewModel.SearchText)
                SearchBox.Text = ViewModel.SearchText;
        }

        #region View options

        private void ViewOption_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioMenuFlyoutItem item)
                return;

            switch (item.Tag?.ToString())
            {
                case "Details":
                    ViewModel.ViewMode = ViewMode.Details;
                    break;
                case "Small":
                    ViewModel.ThumbnailSize = ThumbnailSize.Small;
                    ViewModel.ViewMode = ViewMode.Grid;
                    ApplyGridItemSize();
                    break;
                case "Large":
                    ViewModel.ThumbnailSize = ThumbnailSize.Large;
                    ViewModel.ViewMode = ViewMode.Grid;
                    ApplyGridItemSize();
                    break;
                case "Medium":
                    ViewModel.ThumbnailSize = ThumbnailSize.Medium;
                    ViewModel.ViewMode = ViewMode.Grid;
                    ApplyGridItemSize();
                    break;
            }
        }

        private void MediaGridView_Loaded(object sender, RoutedEventArgs e)
        {
            // The panel may not exist until the first layout pass; retry once it does.
            if (!ApplyGridItemSize())
            {
                void OnLayoutUpdated(object? s, object args)
                {
                    if (ApplyGridItemSize())
                        MediaGridView.LayoutUpdated -= OnLayoutUpdated;
                }
                MediaGridView.LayoutUpdated += OnLayoutUpdated;
            }
        }

        private bool ApplyGridItemSize()
        {
            (double width, double height) = ViewModel.ThumbnailSize switch
            {
                ThumbnailSize.Small => (152.0, 168.0),
                ThumbnailSize.Large => (292.0, 262.0),
                _ => (220.0, 203.0),
            };

            if (MediaGridView.ItemsPanelRoot is not ItemsWrapGrid wrapGrid)
                return false;

            wrapGrid.ItemWidth = width;
            wrapGrid.ItemHeight = height;
            return true;
        }

        #endregion

        private void SearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                ViewModel.SearchText = sender.Text;
        }

        private void MediaGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is VideoFileItem item)
                MediaSelected?.Invoke(this, item.FilePath);
        }

        private void SortMode_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioMenuFlyoutItem item &&
                Enum.TryParse(item.Tag?.ToString(), out SortMode mode))
            {
                ViewModel.SortBy = mode;
            }
        }

        private void SortDirection_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioMenuFlyoutItem item)
                ViewModel.SortDescending = item.Tag?.ToString() == "Descending";
        }

        private void PageSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PageSizeCombo.SelectedItem is ComboBoxItem item &&
                int.TryParse(item.Content?.ToString(), out int size))
            {
                ViewModel.PageSize = size;
            }
        }

        private void FirstPage_Click(object sender, RoutedEventArgs e) => ViewModel.GoToFirstPage();
        private void PreviousPage_Click(object sender, RoutedEventArgs e) => ViewModel.GoToPreviousPage();
        private void NextPage_Click(object sender, RoutedEventArgs e) => ViewModel.GoToNextPage();
        private void LastPage_Click(object sender, RoutedEventArgs e) => ViewModel.GoToLastPage();
    }
}
