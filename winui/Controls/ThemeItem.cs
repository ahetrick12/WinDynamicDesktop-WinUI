// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;

namespace WinDynamicDesktop.Controls
{
    /// <summary>An entry in the theme list. The theme ID is null for "None".</summary>
    public partial class ThemeItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public string ThemeId { get; }
        public string Name { get; }

        private bool isFavorite;
        public bool IsFavorite
        {
            get => isFavorite;
            set
            {
                isFavorite = value;
                Notify(nameof(Label));
            }
        }

        private bool isApplied;
        public bool IsApplied
        {
            get => isApplied;
            set
            {
                isApplied = value;
                Notify(nameof(LabelWeight));
                Notify(nameof(AppliedVisibility));
            }
        }

        private ImageSource thumbnail;
        public ImageSource Thumbnail
        {
            get => thumbnail;
            set
            {
                thumbnail = value;
                Notify(nameof(Thumbnail));
            }
        }

        public string Label => isFavorite ? "★ " + Name : Name;
        public Windows.UI.Text.FontWeight LabelWeight => isApplied ? FontWeights.SemiBold : FontWeights.Normal;
        public Visibility AppliedVisibility => isApplied ? Visibility.Visible : Visibility.Collapsed;

        public ThemeItem(string themeId, string name)
        {
            ThemeId = themeId;
            Name = name;
        }

        public override string ToString() => Name;

        private void Notify(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    /// <summary>Pixels that can be read on any thread and turned into an image on the UI thread.</summary>
    internal record ThumbnailPixels(byte[] Data, int Width, int Height)
    {
        // Same limit as GetThumbnailSize in the core, which needs a WinForms control to work out the DPI
        public static Size GetSize(double scale)
        {
            int width = Math.Min((int)(192 * scale), 256);
            return new Size(width, width * 9 / 16);
        }

        public static ThumbnailPixels ForTheme(ThemeConfig theme, Size size)
        {
            using Image image = ThemeThumbLoader.GetThumbnailImage(theme, size, true);

            // The core saves new thumbnails from its ListView, which isn't used here
            string cachePath = Path.Combine("themes", theme.themeId, "thumbnail.png");
            if (Directory.Exists(Path.GetDirectoryName(cachePath)) && !File.Exists(cachePath))
            {
                try
                {
                    image.Save(cachePath, ImageFormat.Png);
                }
                catch (Exception exc) when (exc is ExternalException or IOException or UnauthorizedAccessException)
                {
                    LoggingHandler.LogMessage("Failed to save thumbnail for '{0}' theme: {1}", theme.themeId,
                        exc.ToString());
                }
            }
            return FromImage(image);
        }

        public WriteableBitmap ToImageSource()
        {
            var bitmap = new WriteableBitmap(Width, Height);
            using Stream stream = bitmap.PixelBuffer.AsStream();
            stream.Write(Data, 0, Data.Length);
            return bitmap;
        }

        private static ThumbnailPixels FromImage(Image image)
        {
            using var bitmap = new Bitmap(image);
            BitmapData bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly,
                PixelFormat.Format32bppPArgb);
            try
            {
                var data = new byte[bitmap.Width * bitmap.Height * 4];
                Marshal.Copy(bits.Scan0, data, 0, data.Length);
                return new ThumbnailPixels(data, bitmap.Width, bitmap.Height);
            }
            finally
            {
                bitmap.UnlockBits(bits);
            }
        }
    }
}
