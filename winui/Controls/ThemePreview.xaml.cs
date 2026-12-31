// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace WinDynamicDesktop.Controls
{
    /// <summary>
    /// Slideshow of a theme's images. The fade is a XAML opacity animation, which runs on the compositor, so between
    /// image changes this uses no CPU.
    /// </summary>
    public sealed partial class ThemePreview : UserControl
    {
        private static readonly TimeSpan imageTime = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan fadeTime = TimeSpan.FromMilliseconds(600);

        public event EventHandler DownloadRequested;

        private readonly DispatcherQueueTimer timer;
        private Storyboard fade;
        private List<PreviewImage> images = new List<PreviewImage>();
        private int index;
        private int themeVersion;  // Changes with each theme, so that results for an earlier one can be dropped
        private int imageVersion;
        private bool isPlaying = true;
        private bool isPointerOver;
        private bool isActive = true;

        public ThemePreview()
        {
            InitializeComponent();
            timer = DispatcherQueue.CreateTimer();
            timer.Interval = imageTime;
            timer.IsRepeating = false;
            timer.Tick += (sender, e) => GoTo(index + 1);
            Unloaded += (sender, e) => Clear();
        }

        /// <summary>Set to false while the window can't be seen, to stop the slideshow.</summary>
        public bool IsActive
        {
            get => isActive;
            set
            {
                isActive = value;
                UpdateTimer();
            }
        }

        /// <summary>Previews a theme, or the image at <paramref name="imagePath"/> if the theme is null.</summary>
        internal void Show(ThemeConfig theme, string imagePath)
        {
            int version = ++themeVersion;
            bool isDownloaded = theme == null || ThemeManager.IsThemeDownloaded(theme);
            sizeText.Text = "";

            if (theme != null)
            {
                (images, index) = PreviewImages.ForTheme(theme);
                titleText.Text = ThemeManager.GetThemeName(theme);
                authorText.Text = ThemeManager.GetThemeAuthor(theme) ?? "";

                Action<string> setSize = size => DispatcherQueue.TryEnqueue(() =>
                {
                    if (version == themeVersion)
                    {
                        sizeText.Text = size;
                        sizeBox.Visibility = Visibility.Visible;
                    }
                });
                if (isDownloaded)
                {
                    ThemeManager.CalcThemeInstallSize(theme, setSize);
                }
                else
                {
                    ThemeManager.CalcThemeDownloadSize(theme, setSize);
                }
            }
            else
            {
                images = new List<PreviewImage> { new PreviewImage("", imagePath) };
                index = 0;
                authorText.Text = "Microsoft";
            }

            controls.Visibility = theme != null ? Visibility.Visible : Visibility.Collapsed;
            sizeBox.Visibility = Visibility.Collapsed;
            authorBox.Visibility = authorText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            downloadButton.Visibility = isDownloaded ? Visibility.Collapsed : Visibility.Visible;
            pager.Visibility = isDownloaded ? Visibility.Visible : Visibility.Collapsed;
            previousButton.Visibility = nextButton.Visibility = playButton.Visibility =
                images.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

            // Setting the count can move the selection, which must not start loading another image
            pager.SelectedIndexChanged -= OnPagerIndexChanged;
            pager.NumberOfPages = images.Count;
            pager.SelectedPageIndex = index;
            pager.SelectedIndexChanged += OnPagerIndexChanged;

            ShowImage();
        }

        public void Clear()
        {
            themeVersion++;
            imageVersion++;
            timer.Stop();
            fade?.Stop();
            images = new List<PreviewImage>();
            backImage.Source = frontImage.Source = null;
        }

        private void GoTo(int newIndex)
        {
            if (images.Count == 0)
            {
                return;
            }

            newIndex = (newIndex + images.Count) % images.Count;
            if (newIndex != index)
            {
                index = newIndex;
                pager.SelectedPageIndex = index;
                ShowImage();
            }
        }

        private async void ShowImage()
        {
            int version = ++imageVersion;
            timer.Stop();
            if (images.Count == 0)
            {
                FinishFade();
                backImage.Source = null;
                return;
            }

            PreviewImage image = images[index];
            previewText.Text = image.Text;
            BitmapImage bitmap = await LoadAsync(image);
            if (version != imageVersion)
            {
                return;  // Another image was selected in the meantime
            }

            if (bitmap != null)
            {
                FinishFade();
                frontImage.Opacity = 0;
                frontImage.Source = bitmap;

                var animation = new DoubleAnimation
                {
                    From = 0,
                    To = 1,
                    Duration = fadeTime,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                };
                Storyboard.SetTarget(animation, frontImage);
                Storyboard.SetTargetProperty(animation, "Opacity");
                fade = new Storyboard();
                fade.Children.Add(animation);
                fade.Completed += (sender, e) =>
                {
                    if (ReferenceEquals(sender, fade))
                    {
                        FinishFade();
                    }
                };
                fade.Begin();
            }
            UpdateTimer();
        }

        // Makes the incoming image the permanent one
        private void FinishFade()
        {
            if (fade != null)
            {
                backImage.Source = frontImage.Source;
                fade.Stop();
                fade = null;
                frontImage.Opacity = 0;
                frontImage.Source = null;
            }
        }

        private async Task<BitmapImage> LoadAsync(PreviewImage image)
        {
            try
            {
                // Decode at the size it's shown at, since theme images are often 5K or larger. Reading the file into
                // memory first means it isn't locked when the theme gets deleted or replaced.
                double width = ActualWidth > 0 ? ActualWidth : 960;
                byte[] data = await Task.Run(() =>
                {
                    using Stream stream = image.Open() ?? throw new FileNotFoundException(null, image.Path);
                    using var memory = new MemoryStream();
                    stream.CopyTo(memory);
                    return memory.ToArray();
                });
                var bitmap = new BitmapImage
                {
                    DecodePixelType = DecodePixelType.Logical,
                    DecodePixelWidth = (int)Math.Ceiling(width)
                };
                await bitmap.SetSourceAsync(new MemoryStream(data).AsRandomAccessStream());
                return bitmap;
            }
            catch (Exception exc)
            {
                LoggingHandler.LogMessage("Failed to preview '{0}': {1}", image.Path, exc.ToString());
                return null;
            }
        }

        private void UpdateTimer()
        {
            timer.Stop();
            if (isPlaying && isActive && !isPointerOver && images.Count > 1)
            {
                timer.Start();
            }
        }

        private void OnPointerEntered(object sender, PointerRoutedEventArgs e)
        {
            isPointerOver = true;
            UpdateTimer();
        }

        private void OnPointerExited(object sender, PointerRoutedEventArgs e)
        {
            isPointerOver = false;
            UpdateTimer();
        }

        private void OnPlayClick(object sender, RoutedEventArgs e)
        {
            isPlaying = !isPlaying;
            playIcon.Glyph = isPlaying ? "\uE769" : "\uE768";
            UpdateTimer();
        }

        private void OnPreviousClick(object sender, RoutedEventArgs e)
        {
            GoTo(index - 1);
        }

        private void OnNextClick(object sender, RoutedEventArgs e)
        {
            GoTo(index + 1);
        }

        private void OnPagerIndexChanged(PipsPager sender, PipsPagerSelectedIndexChangedEventArgs e)
        {
            GoTo(sender.SelectedPageIndex);
        }

        private void OnDownloadClick(object sender, RoutedEventArgs e)
        {
            DownloadRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
