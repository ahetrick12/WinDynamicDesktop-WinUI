// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    public sealed partial class LanguageDialog : FluentWindow
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;
        private readonly List<(string Code, string Name)> languages = new List<(string, string)>();

        public LanguageDialog()
        {
            InitializeComponent();

            foreach (string langCode in Localization.languageCodes)
            {
                try
                {
                    languages.Add((langCode, new CultureInfo(langCode).NativeName));
                }
                catch (CultureNotFoundException) { /* Do nothing */ }
            }
            languages.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCulture));

            comboBox1.ItemsSource = languages.Select(l => l.Name).ToList();
            comboBox1.SelectedIndex = languages.FindIndex(l => l.Code == Localization.currentLocale);
            comboBox1.SelectionChanged += (sender, e) => okButton.IsEnabled = comboBox1.SelectedIndex != -1;
            okButton.IsEnabled = comboBox1.SelectedIndex != -1;

            AddEscapeKey(root);
            SizeToContent(root, 420);
        }

        private async void okButton_Click(object sender, RoutedEventArgs e)
        {
            await Task.Yield();  // Leave the XAML event handler, since this can show a message
            string languageCode = languages[comboBox1.SelectedIndex].Code;

            if (languageCode != Localization.currentLocale)
            {
                Localization.currentLocale = languageCode;

                if (AppContext.notifyIcon == null)  // Has UI been loaded yet?
                {
                    Localization.LoadLocaleFromFile();
                }

                JsonConfig.settings.language = languageCode;

                if (AppContext.notifyIcon != null)
                {
                    DialogResult result = MessageDialog.ShowQuestion(_("WinDynamicDesktop needs to restart for the " +
                        "language to change. Do you want to restart the app now?"), _("Question"));

                    if (result == DialogResult.Yes)
                    {
                        JsonConfig.ReloadConfig();
                    }
                }
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            RequestClose();
        }
    }
}
