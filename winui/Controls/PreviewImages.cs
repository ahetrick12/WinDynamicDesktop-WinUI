// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace WinDynamicDesktop.Controls
{
    /// <summary>One image in the preview: either a file in the theme folder or an embedded resource.</summary>
    internal record PreviewImage(string Text, string Path)
    {
        public Stream Open()
        {
            return File.Exists(Path) ? File.OpenRead(Path) :
                Assembly.GetExecutingAssembly().GetManifestResourceStream(Path);
        }
    }

    /// <summary>
    /// Works out which images to preview and which one to start with. Ported from PreviewTheme in
    /// src/Skia/ThemePreviewerViewModel.cs, and has no dependency on any UI framework.
    /// </summary>
    internal static class PreviewImages
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;

        public static (List<PreviewImage> Images, int ActiveIndex) ForTheme(ThemeConfig theme)
        {
            return ThemeManager.IsThemeDownloaded(theme) ? ForInstalledTheme(theme) : ForMissingTheme(theme);
        }

        private static (List<PreviewImage>, int) ForInstalledTheme(ThemeConfig theme)
        {
            var images = new List<PreviewImage>();
            string themePath = ThemeManager.GetThemeDirectory(theme);
            List<DateTime> imageTimes = SolarScheduler.GetAllImageTimes(theme);

            int activeIndex = imageTimes.FindLastIndex(time => time <= DateTime.Now);
            if (activeIndex == -1)
            {
                activeIndex = imageTimes.FindLastIndex(time => time.AddDays(-1) <= DateTime.Now);
            }

            void AddSegment(string name, int[] imageList)
            {
                for (int i = 0; i < imageList.Length; i++)
                {
                    DateTime time = imageTimes[images.Count];
                    string text = time == DateTime.MinValue ?  // Image not active
                        string.Format(_("Previewing {0} ({1}/{2})"), name, i + 1, imageList.Length) :
                        string.Format(_("Previewing {0} at {1}"), name, time.ToShortTimeString());
                    string filename = theme.imageFilename.Replace("*", imageList[i].ToString());
                    images.Add(new PreviewImage(text, Path.Combine(themePath, filename)));
                }
            }

            if (theme.sunriseImageList != null && !theme.sunriseImageList.SequenceEqual(theme.dayImageList))
            {
                AddSegment(_("Sunrise"), theme.sunriseImageList);
            }
            AddSegment(_("Day"), theme.dayImageList);
            if (theme.sunsetImageList != null && !theme.sunsetImageList.SequenceEqual(theme.dayImageList))
            {
                AddSegment(_("Sunset"), theme.sunsetImageList);
            }
            AddSegment(_("Night"), theme.nightImageList);

            return (images, Math.Clamp(activeIndex, 0, images.Count - 1));
        }

        private static (List<PreviewImage>, int) ForMissingTheme(ThemeConfig theme)
        {
            var images = new List<PreviewImage>();
            string[] resourceNames = Assembly.GetExecutingAssembly().GetManifestResourceNames();

            bool AddSegment(string name, string suffix)
            {
                string resourceName = $"WinDynamicDesktop.resources.images.{theme.themeId}_{suffix}.jpg";
                if (!resourceNames.Contains(resourceName))
                {
                    return false;
                }
                images.Add(new PreviewImage(string.Format(_("Previewing {0}"), name), resourceName));
                return true;
            }

            bool hasSunrise = AddSegment(_("Sunrise"), "sunrise");
            AddSegment(_("Day"), "day");
            bool hasSunset = AddSegment(_("Sunset"), "sunset");
            AddSegment(_("Night"), "night");

            SolarData solarData = SunriseSunsetService.GetSolarData(DateTime.Today);
            DaySegmentData segmentData = SolarScheduler.GetDaySegmentData(solarData, DateTime.Now);
            int activeIndex = hasSunrise && hasSunset ? segmentData.segment4 : segmentData.segment2;
            return (images, Math.Clamp(activeIndex, 0, Math.Max(0, images.Count - 1)));
        }
    }
}
