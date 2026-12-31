// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.ApplicationModel.DataTransfer;
using WinDynamicDesktop.Controls;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    public sealed partial class ThemeDialog : FluentWindow
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;
        private static string importFolder = "";

        private readonly string windowsWallpaper = ThemeThumbLoader.GetWindowsWallpaper(false);
        private readonly string windowsLockScreen = ThemeThumbLoader.GetWindowsWallpaper(true);

        private readonly ThemeItem noneItem = new ThemeItem(null, _("None"));
        private readonly List<ThemeItem> allItems = new List<ThemeItem>();
        private readonly ObservableCollection<ThemeItem> visibleItems = new ObservableCollection<ThemeItem>();
        private readonly ToolStripItem[] advancedItems;
        private readonly TaskCompletionSource loaded = new TaskCompletionSource();
        private readonly SemaphoreSlim overlayLock = new SemaphoreSlim(1);  // Only one ContentDialog can be open
        private bool isUpdatingList;

        public ThemeDialog()
        {
            InitializeComponent();
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(titleBar);
            SetInitialSize();

            // The arrow is drawn by the button here, but it's part of upstream's translated text
            advancedButton.Content = _("Advanced ▼").Replace("▼", "").Trim();
            advancedItems = ThemeShuffler.GetMenuItems().Append(new ToolStripSeparator())
                .Concat(LockScreenChanger.GetMenuItems()).ToArray();

            themeList.ItemsSource = visibleItems;
            AddDisplays();
            ReloadItems(JsonConfig.firstRun && GetAppliedThemeId() == null ? "Mojave_Desert" : GetAppliedThemeId());

            // Don't run the slideshow while nobody can see it
            VisibilityChanged += (sender, e) => preview.IsActive = e.Visible;
            root.Loaded += (sender, e) => loaded.TrySetResult();
            FormClosed += (sender, e) => preview.Clear();
        }

        private ThemeItem SelectedItem => themeList.SelectedItem as ThemeItem;

        private bool IsLockScreenSelected =>
            UwpDesktop.IsUwpSupported() && displayComboBox.SelectedIndex == displayComboBox.Items.Count - 1;

        private static ThemeConfig FindTheme(ThemeItem item)
        {
            return item?.ThemeId == null ? null : ThemeManager.themeSettings.Find(t => t.themeId == item.ThemeId);
        }

        private void SetInitialSize()
        {
            // As in upstream, make the preview match the shape of the screen
            System.Drawing.Rectangle screen = Screen.FromHandle(Handle).Bounds;
            double height = Math.Max(560, screen.Height / Scale * 5 / 8);
            double width = 480 + (height - 116) * screen.Width / screen.Height;
            SetSize(Math.Max(960, width), height, true);
            var presenter = (Microsoft.UI.Windowing.OverlappedPresenter)AppWindow.Presenter;
            presenter.PreferredMinimumWidth = (int)(900 * Scale);
            presenter.PreferredMinimumHeight = (int)(480 * Scale);
        }

        #region Displays

        private void AddDisplays()
        {
            displayComboBox.Items.Add(_("All Displays"));
            string[] displayNames = ThemeDialogUtils.GetDisplayNames();
            for (int i = 0; i < displayNames.Length; i++)
            {
                displayComboBox.Items.Add(string.Format(_("Display {0}: {1}"), i + 1, displayNames[i]));
            }
            if (UwpDesktop.IsUwpSupported())
            {
                displayComboBox.Items.Add(_("Lock Screen"));
            }

            int activeIndex = Array.FindIndex(JsonConfig.settings.activeThemes ?? Array.Empty<string>(),
                themeId => themeId != null);
            // A display may have been unplugged since its theme was chosen
            displayComboBox.SelectedIndex = activeIndex <= displayNames.Length ? Math.Max(0, activeIndex) : 0;
        }

        private string GetAppliedThemeId()
        {
            if (IsLockScreenSelected)
            {
                return JsonConfig.settings.lockScreenTheme;
            }
            return JsonConfig.settings.activeThemes?.ElementAtOrDefault(displayComboBox.SelectedIndex);
        }

        private void displayComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (allItems.Count == 0)
            {
                return;  // Still being set up
            }

            UpdateAppliedItem();
            LoadNoneThumbnail();
            ThemeItem applied = visibleItems.FirstOrDefault(item => item.IsApplied);
            if (applied != null && applied != SelectedItem)
            {
                Select(applied);
            }
            else if (SelectedItem == noneItem)
            {
                UpdatePreview();  // Shows a different image for the lock screen
            }
        }

        private void UpdateAppliedItem()
        {
            string themeId = GetAppliedThemeId();
            foreach (ThemeItem item in allItems)
            {
                item.IsApplied = item.ThemeId == themeId;
            }
        }

        #endregion

        #region Theme list

        private void ReloadItems(string selectThemeId)
        {
            Dictionary<string, ThemeItem> oldItems = allItems.Where(item => item != noneItem)
                .ToDictionary(item => item.ThemeId);
            string[] favorites = JsonConfig.settings.favoriteThemes ?? Array.Empty<string>();

            allItems.Clear();
            allItems.Add(noneItem);
            foreach (ThemeConfig theme in ThemeManager.themeSettings)
            {
                ThemeItem item = oldItems.GetValueOrDefault(theme.themeId) ??
                    new ThemeItem(theme.themeId, ThemeManager.GetThemeName(theme));
                item.IsFavorite = favorites.Contains(theme.themeId);
                allItems.Add(item);
            }

            UpdateAppliedItem();
            ApplyFilter(selectThemeId);
            LoadNoneThumbnail();
            LoadThumbnails(allItems.Where(item => item.ThemeId != null && item.Thumbnail == null).ToArray());
        }

        private void ApplyFilter(string selectThemeId)
        {
            string searchText = searchBox.Text.Trim();
            IEnumerable<ThemeItem> items = allItems.Where(item =>
                item.Name.Contains(searchText, StringComparison.CurrentCultureIgnoreCase));
            if (JsonConfig.settings.showInstalledOnly)
            {
                items = items.Where(item => item.ThemeId == null || ThemeManager.IsThemeDownloaded(FindTheme(item)));
            }

            isUpdatingList = true;
            visibleItems.Clear();
            foreach (ThemeItem item in items.OrderBy(item => item.ThemeId != null).ThenByDescending(i => i.IsFavorite)
                .ThenBy(item => item.Name, StringComparer.CurrentCulture))
            {
                visibleItems.Add(item);
            }
            isUpdatingList = false;

            Select(visibleItems.FirstOrDefault(item => item.ThemeId == selectThemeId) ??
                visibleItems.FirstOrDefault());
        }

        private void Select(ThemeItem item)
        {
            isUpdatingList = true;
            themeList.SelectedItem = item;
            isUpdatingList = false;
            if (item != null)
            {
                themeList.ScrollIntoView(item);
            }
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            applyButton.IsEnabled = SelectedItem != null;
            preview.Show(FindTheme(SelectedItem), IsLockScreenSelected ? windowsLockScreen : windowsWallpaper);
        }

        private void LoadNoneThumbnail()
        {
            noneItem.Thumbnail = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = 192,
                UriSource = new Uri(IsLockScreenSelected ? windowsLockScreen : windowsWallpaper)
            };
        }

        private async void LoadThumbnails(ThemeItem[] items)
        {
            System.Drawing.Size size = ThumbnailPixels.GetSize(Scale);
            foreach (ThemeItem item in items)
            {
                ThemeConfig theme = FindTheme(item);
                if (theme == null)
                {
                    continue;  // Deleted in the meantime
                }

                try
                {
                    ThumbnailPixels pixels = await Task.Run(() => ThumbnailPixels.ForTheme(theme, size));
                    item.Thumbnail = pixels.ToImageSource();
                }
                catch (Exception exc)
                {
                    LoggingHandler.LogMessage("Failed to generate thumbnail for '{0}' theme: {1}", theme.themeId,
                        exc.ToString());
                    ThemeLoader.HandleError(new FailedToCreateThumbnail(theme.themeId));
                    allItems.Remove(item);
                    visibleItems.Remove(item);
                }
            }
        }

        private void themeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!isUpdatingList)
            {
                UpdatePreview();
            }
        }

        private void searchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e)
        {
            ApplyFilter(SelectedItem?.ThemeId);
        }

        private void themeList_ContextRequested(UIElement sender, ContextRequestedEventArgs e)
        {
            var element = e.OriginalSource as FrameworkElement;
            ThemeItem item = (element as GridViewItem)?.Content as ThemeItem ?? element?.DataContext as ThemeItem;
            if (item == null)
            {
                return;
            }

            ThemeConfig theme = FindTheme(item);
            bool isWindowsTheme = item.ThemeId == DefaultThemes.GetWindowsTheme()?.themeId;
            bool isDefaultTheme = theme == null || isWindowsTheme || ThemeManager.defaultThemes.Contains(item.ThemeId);

            var favoriteItem = new MenuFlyoutItem
            {
                Text = item.IsFavorite ? _("Remove from favorites") : _("Add to favorites"),
                IsEnabled = theme != null
            };
            favoriteItem.Click += (s, args) => ToggleFavorite(item);
            var deleteItem = new MenuFlyoutItem
            {
                Text = isDefaultTheme ? _("Delete") : _("Delete permanently"),
                IsEnabled = theme != null && ThemeManager.IsThemeDownloaded(theme) && !isWindowsTheme
            };
            deleteItem.Click += (s, args) => DeleteTheme(item, theme);
            var installedItem = new ToggleMenuFlyoutItem
            {
                Text = _("Show only installed themes"),
                IsChecked = JsonConfig.settings.showInstalledOnly
            };
            installedItem.Click += (s, args) =>
            {
                JsonConfig.settings.showInstalledOnly = installedItem.IsChecked;
                ApplyFilter(SelectedItem?.ThemeId);
            };

            var menu = new MenuFlyout();
            menu.Items.Add(favoriteItem);
            menu.Items.Add(deleteItem);
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(installedItem);
            if (e.TryGetPosition(element, out Windows.Foundation.Point position))
            {
                menu.ShowAt(element, position);
            }
            else
            {
                menu.ShowAt(element);
            }
            e.Handled = true;
        }

        private void ToggleFavorite(ThemeItem item)
        {
            item.IsFavorite = !item.IsFavorite;
            string[] favorites = JsonConfig.settings.favoriteThemes ?? Array.Empty<string>();
            JsonConfig.settings.favoriteThemes = item.IsFavorite ? favorites.Append(item.ThemeId).ToArray() :
                favorites.Where(themeId => themeId != item.ThemeId).ToArray();
            ApplyFilter(SelectedItem?.ThemeId);
        }

        // Ported from ThemeDialogUtils.DeleteTheme, which needs a ListView
        private async void DeleteTheme(ThemeItem item, ThemeConfig theme)
        {
            await Task.Yield();  // Leave the XAML event handler, since this can show a message
            string[] activeThemes = JsonConfig.settings.activeThemes;
            bool isActive = !JsonConfig.IsNullOrEmpty(activeThemes) && (activeThemes[0] == theme.themeId ||
                (activeThemes[0] == null && activeThemes.Contains(theme.themeId)));
            if (isActive || JsonConfig.settings.lockScreenTheme == theme.themeId)
            {
                MessageDialog.ShowWarning(string.Format(_("The '{0}' theme cannot be deleted because it is " +
                    "currently active for one or more displays."), ThemeManager.GetThemeName(theme)), _("Error"));
                return;
            }

            DialogResult result = MessageDialog.ShowQuestion(string.Format(_("Are you sure you want to remove " +
                "the '{0}' theme?"), ThemeManager.GetThemeName(theme)), _("Question"), MessageBoxIcon.Warning);
            if (result != DialogResult.Yes)
            {
                return;
            }

            await Task.Run(() => ThemeManager.RemoveTheme(theme));
            ReloadItems(SelectedItem?.ThemeId);
        }

        #endregion

        #region Apply and download

        private void ApplySelectedTheme(ThemeItem item)
        {
            string themeId = item.ThemeId;
            int displayIndex = displayComboBox.SelectedIndex;
            List<string> activeThemes = JsonConfig.IsNullOrEmpty(JsonConfig.settings.activeThemes) ?
                new List<string> { null } : JsonConfig.settings.activeThemes.ToList();

            if (displayIndex == 0)
            {
                activeThemes[0] = themeId;
                if (themeId == null)
                {
                    activeThemes.RemoveRange(1, activeThemes.Count - 1);
                }
            }
            else if (IsLockScreenSelected)
            {
                if (!ThemeDialogUtils.UpdateConfigForLockScreen(themeId))
                {
                    return;
                }
                JsonConfig.settings.lockScreenTheme = themeId;
            }
            else
            {
                ThemeDialogUtils.UpdateConfigForDisplay(activeThemes);
                activeThemes[displayIndex] = themeId;
            }

            JsonConfig.settings.activeThemes = activeThemes.ToArray();
            UpdateAppliedItem();

            if (themeId != null)
            {
                ThemeShuffler.AddThemeToHistory(themeId);
                AppContext.scheduler.Run(true);
                AppContext.ShowPopup(string.Format(_("New theme applied: {0}"), item.Name));
            }
            else
            {
                AppContext.scheduler.Run(true, new DisplayEvent()
                {
                    displayIndex = IsLockScreenSelected ? DisplayEvent.LockScreenIndex : displayIndex - 1,
                    lastImagePath = IsLockScreenSelected ? windowsLockScreen : windowsWallpaper
                });
            }
        }

        private async Task<bool> DownloadTheme(ThemeItem item)
        {
            bool isDownloaded = false;
            await RunOverlay(async () =>
            {
                var dialog = new DownloadDialog(this) { XamlRoot = root.XamlRoot };
                isDownloaded = await dialog.RunAsync(FindTheme(item));
            });

            if (isDownloaded && SelectedItem == item)
            {
                UpdatePreview();
            }
            return isDownloaded;
        }

        private async Task RunOverlay(Func<Task> action)
        {
            await loaded.Task;
            await Task.Yield();  // Leave the XAML event handler, since this can show a message
            await overlayLock.WaitAsync();
            try
            {
                await action();
            }
            finally
            {
                overlayLock.Release();
            }
        }

        private async void applyButton_Click(object sender, RoutedEventArgs e)
        {
            ThemeItem item = SelectedItem;
            ThemeConfig theme = FindTheme(item);
            applyButton.IsEnabled = false;
            await Task.Yield();  // Leave the XAML event handler, since this can show a message

            try
            {
                if (theme != null && ThemeManager.IsThemePreinstalled(theme))
                {
                    await Task.Run(() => DefaultThemes.InstallWindowsTheme(theme));
                }

                if (theme == null || ThemeManager.IsThemeDownloaded(theme) || await DownloadTheme(item))
                {
                    ApplySelectedTheme(item);
                }
            }
            finally
            {
                applyButton.IsEnabled = SelectedItem != null;
            }
        }

        private async void preview_DownloadRequested(object sender, EventArgs e)
        {
            await DownloadTheme(SelectedItem);
        }

        #endregion

        #region Import

        // Also called by the core when theme files are opened with the app
        public async void ImportThemes(List<string> themePaths)
        {
            await RunOverlay(async () =>
            {
                string[] duplicates = themePaths.Select(Path.GetFileNameWithoutExtension)
                    .Select(themeId => ThemeManager.themeSettings.Find(t => t.themeId == themeId))
                    .Where(theme => theme != null).Select(ThemeManager.GetThemeName).ToArray();

                if (duplicates.Length > 0)
                {
                    DialogResult result = MessageDialog.ShowQuestion(string.Format(_("The following themes are " +
                        "already installed:\n\t{0}\n\nDo you want to overwrite them?"),
                        string.Join("\n\t", duplicates)), _("Question"), MessageBoxIcon.Warning);
                    if (result != DialogResult.Yes)
                    {
                        return;
                    }
                }

                var dialog = new ImportDialog(this) { XamlRoot = root.XamlRoot };
                await dialog.RunAsync(themePaths, FinishImport);
            });
        }

        private Task FinishImport()
        {
            string[] importedIds = ThemeManager.importedThemes.Select(theme => theme.themeId).ToArray();
            ThemeManager.importedThemes.Clear();
            if (importedIds.Length == 0)
            {
                return Task.CompletedTask;
            }

            // Drop the old entries, so that the name and thumbnail of an overwritten theme are updated
            allItems.RemoveAll(item => importedIds.Contains(item.ThemeId));
            searchBox.Text = "";
            ReloadItems(importedIds.Order().Last());
            return Task.CompletedTask;
        }

        private async void importButton_Click(object sender, RoutedEventArgs e)
        {
            await Task.Yield();  // Leave the XAML event handler, since this can show a message
            using var dialog = new OpenFileDialog
            {
                Filter = string.Format(_("Theme files|{0}|All files|{1}"), "*.ddw;*.zip;*.json", "*.*"),
                Title = _("Import Theme"),
                InitialDirectory = importFolder,
                Multiselect = true
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                importFolder = Path.GetDirectoryName(dialog.FileNames[0]);
                ImportThemes(dialog.FileNames.ToList());
            }
        }

        private void themeList_DragOver(object sender, Microsoft.UI.Xaml.DragEventArgs e)
        {
            e.AcceptedOperation = e.DataView.Contains(StandardDataFormats.StorageItems) ?
                DataPackageOperation.Copy : DataPackageOperation.None;
        }

        private async void themeList_Drop(object sender, Microsoft.UI.Xaml.DragEventArgs e)
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                return;
            }

            var files = await e.DataView.GetStorageItemsAsync();
            List<string> paths = files.Select(f => f.Path).Where(ThemeDialogUtils.IsAcceptableThemeFile).ToList();
            if (paths.Count > 0)
            {
                ImportThemes(paths);
            }
        }

        #endregion

        private void advancedMenu_Opening(object sender, object e)
        {
            LockScreenChanger.UpdateMenuItems(IsLockScreenSelected ? null : displayComboBox.SelectedIndex);
            MenuBuilder.Fill(advancedMenu.Items, advancedItems);
        }

        private void closeButton_Click(object sender, RoutedEventArgs e)
        {
            RequestClose();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (overlayLock.CurrentCount == 0)
            {
                e.Cancel = true;  // A download or import is still running
                return;
            }

            if (!LaunchSequence.IsThemeReady())
            {
                DialogResult result = MessageDialog.ShowQuestion(_("WinDynamicDesktop cannot dynamically update your " +
                    "wallpaper until you have selected a theme. Are you sure you want to continue without a theme " +
                    "selected?"), _("Question"), MessageBoxIcon.Warning);
                e.Cancel = result != DialogResult.Yes;
            }
        }
    }
}
