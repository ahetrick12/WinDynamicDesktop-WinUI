// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using System;
using System.IO;
using System.Linq;

namespace WinDynamicDesktop.Hosting
{
    /// <summary>Copies themes, scripts and settings from the Microsoft Store app the first time this app runs.</summary>
    internal static class StoreAppImporter
    {
        private const string packagePattern = "*TimothyJohnson.WinDynamicDesktop_*";

        /// <summary>
        /// Imports into the current directory. Must run before anything uses JsonConfig, which checks whether this is
        /// the first run as soon as it's loaded. Returns the error if something couldn't be copied.
        /// </summary>
        public static Exception ImportOnFirstRun()
        {
            if (File.Exists("settings.json"))
            {
                return null;
            }

            try
            {
                string source = FindSource();
                if (source == null)
                {
                    return null;
                }

                CopyFolder(Path.Combine(source, "themes"), "themes");
                CopyFolder(Path.Combine(source, "scripts"), "scripts");
                // Last, so that an import that gets interrupted starts again next time
                File.Copy(Path.Combine(source, "settings.json"), "settings.json");
                return null;
            }
            catch (Exception exc) when (exc is IOException or UnauthorizedAccessException)
            {
                return exc;
            }
        }

        private static string FindSource()
        {
            string source = Environment.GetEnvironmentVariable("WDD_IMPORT_DIR");
            if (source == null && Environment.GetEnvironmentVariable("WDD_DATA_DIR") == null)
            {
                // Skipped with WDD_DATA_DIR because imported settings change the wallpaper, which tests shouldn't do
                string packages = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                source = Directory.Exists(packages) ? Directory.GetDirectories(packages, packagePattern)
                    .Select(path => Path.Combine(path, "LocalState")).FirstOrDefault(HasSettings) : null;
            }
            return source != null && HasSettings(source) ? source : null;
        }

        private static bool HasSettings(string path)
        {
            return File.Exists(Path.Combine(path, "settings.json"));
        }

        private static void CopyFolder(string source, string target)
        {
            if (!Directory.Exists(source))
            {
                return;
            }

            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
            }
            foreach (string folder in Directory.GetDirectories(source))
            {
                CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
            }
        }
    }
}
