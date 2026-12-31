// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Documents;
using System;
using System.Reflection;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    public sealed partial class AboutDialog : FluentWindow
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;
        private const string donateLink = "https://paypal.me/t1m0thyj";
        private const string rateLink = "ms-windows-store://review/?ProductId=9NM8N7DQ3Z5F";

        public AboutDialog()
        {
            InitializeComponent();
            versionText.Text = "WinDynamicDesktop " + GetVersionString();
            copyrightText.Text = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyCopyrightAttribute>().Copyright;
            thanksText.Text = string.Join("\n", _("Apple for the Mojave wallpapers"),
                _("Contributors and translators on GitHub"), _("LocationIQ for their free geocoding API"),
                _("Roundicons from flaticon.com for the icon (licensed by CC 3.0 BY)"));
            AddDonateLine();
            AddEscapeKey(root);
            SizeToContent(root, 480);
        }

        // Also used by the core when it writes error reports
        public static string GetVersionString()
        {
            string versionStr = UpdateChecker.GetCurrentVersion();
            versionStr = versionStr.Remove(versionStr.Length - 2);
            versionStr += UwpDesktop.IsRunningAsUwp() ? " (UWP)" : string.Empty;
            return versionStr;
        }

        private void AddDonateLine()
        {
            // Split on the placeholders rather than formatting, so that the links can go between the text
            string[] parts = _("If you like the app, please consider {0} or {1} :)").Split("{0}");
            string[] tail = parts[^1].Split("{1}");
            if (parts.Length != 2 || tail.Length != 2)
            {
                return;  // This translation orders the links differently
            }

            donateText.Inlines.Add(new Run { Text = parts[0] });
            donateText.Inlines.Add(CreateLink(donateLink, _("donating")));
            donateText.Inlines.Add(new Run { Text = tail[0] });
            donateText.Inlines.Add(CreateLink(rateLink, _("rating it")));
            donateText.Inlines.Add(new Run { Text = tail[1] });
        }

        private static Hyperlink CreateLink(string url, string text)
        {
            var link = new Hyperlink { NavigateUri = new Uri(url) };
            link.Inlines.Add(new Run { Text = text });
            return link;
        }

        private void closeButton_Click(object sender, RoutedEventArgs e)
        {
            RequestClose();
        }
    }
}
