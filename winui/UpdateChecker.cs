// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using RestSharp;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinDynamicDesktop
{
    [Flags]
    public enum RestartFlags
    {
        NONE = 0,
        RESTART_NO_CRASH = 1,
        RESTART_NO_HANG = 2,
        RESTART_NO_PATCH = 4,
        RESTART_NO_REBOOT = 8
    }

    /// <summary>
    /// Replaces upstream's UpdateChecker, which offers to download the original app. This one says when upstream has a
    /// release that hasn't been ported yet. The app's version always matches the upstream code it was built from.
    /// </summary>
    class UpdateChecker
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;
        private const string releaseLink = "https://github.com/t1m0thyj/WinDynamicDesktop/releases/tag/v";
        private static ToolStripMenuItem menuItem;
        private static string popupVersion;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint RegisterApplicationRestart(string pwzCommandline, uint dwFlags);

        public static void Initialize()
        {
            AppContext.notifyIcon.BalloonTipClicked += OnBalloonTipClicked;
            TryCheckAuto();
        }

        public static ToolStripItem[] GetMenuItems()
        {
            menuItem = new ToolStripMenuItem(_("Check for &updates once a week"), null, OnAutoUpdateItemClick);
            menuItem.Checked = JsonConfig.settings.autoUpdateCheck;
            return new ToolStripItem[] { menuItem, new ToolStripSeparator() };
        }

        public static string GetCurrentVersion()
        {
            return Assembly.GetExecutingAssembly().GetName().Version.ToString();
        }

        public static async Task CheckManual()
        {
            string latestVersion = await GetLatestVersion();
            string currentVersion = FormatVersion(GetCurrentVersion());

            if (latestVersion == null)
            {
                MessageDialog.ShowWarning(_("WinDynamicDesktop could not connect to the Internet to check for " +
                    "updates."), _("Error"));
            }
            else if (IsNewer(latestVersion))
            {
                DialogResult result = MessageDialog.ShowQuestion($"WinDynamicDesktop {latestVersion} has been " +
                    $"released. This WinUI version is based on {currentVersion}.\n\nTo update, open its source " +
                    "folder in Claude Code and run /port-upstream.\n\nDo you want to read the release notes?",
                    _("Update Available"));
                if (result == DialogResult.Yes)
                {
                    OpenReleaseNotes(latestVersion);
                }
            }
            else
            {
                MessageDialog.ShowInfo("This WinUI version is based on the latest WinDynamicDesktop release, " +
                    $"{currentVersion}.", _("Up To Date"));
            }
        }

        public static void TryCheckAuto(bool forceIfEnabled = false)
        {
            if (!JsonConfig.settings.autoUpdateCheck)
            {
                return;
            }

            if (JsonConfig.settings.lastUpdateCheckTime != null && !forceIfEnabled)
            {
                DateTime lastUpdateCheck = DateTime.Parse(JsonConfig.settings.lastUpdateCheckTime,
                    CultureInfo.InvariantCulture);
                if ((DateTime.Now - lastUpdateCheck).Days < 7)
                {
                    return;
                }
            }

            Task.Run(CheckAuto);
        }

        private static async Task CheckAuto()
        {
            string latestVersion = await GetLatestVersion();
            if (latestVersion == null)
            {
                return;
            }

            if (IsNewer(latestVersion))
            {
                popupVersion = latestVersion;
                AppContext.ShowPopup($"WinDynamicDesktop {latestVersion} has been released. To update this WinUI " +
                    "version, run /port-upstream in Claude Code. Click here for the release notes.",
                    _("Update Available"));
            }
            JsonConfig.settings.lastUpdateCheckTime = DateTime.Now.ToString(CultureInfo.InvariantCulture);
        }

        private static async Task<string> GetLatestVersion()
        {
            var client = new RestClient("https://api.github.com");
            var request = new RestRequest("repos/t1m0thyj/WinDynamicDesktop/releases/latest");
            var response = await client.ExecuteAsync<GitHubApiData>(request);
            return response.IsSuccessful ? response.Data.tag_name.Substring(1) : null;
        }

        private static bool IsNewer(string latestVersion)
        {
            return new Version(latestVersion) > new Version(FormatVersion(GetCurrentVersion()));
        }

        // Upstream's releases have three parts, while assembly versions have four
        private static string FormatVersion(string version)
        {
            return new Version(version).ToString(3);
        }

        private static void OpenReleaseNotes(string version)
        {
            Process.Start(new ProcessStartInfo(releaseLink + version) { UseShellExecute = true });
        }

        private static void OnAutoUpdateItemClick(object sender, EventArgs e)
        {
            JsonConfig.settings.autoUpdateCheck = !JsonConfig.settings.autoUpdateCheck;
            menuItem.Checked = JsonConfig.settings.autoUpdateCheck;
            TryCheckAuto(true);
        }

        private static void OnBalloonTipClicked(object sender, EventArgs e)
        {
            if (AppContext.notifyIcon.BalloonTipTitle == _("Update Available") && popupVersion != null)
            {
                OpenReleaseNotes(popupVersion);
            }
        }
    }
}
