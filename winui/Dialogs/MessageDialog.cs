// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    /// <summary>Same methods as upstream's MessageDialog, shown as a WinUI window.</summary>
    class MessageDialog
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;

        public static DialogResult ShowError(string message, string title = null)
        {
            return Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static DialogResult ShowInfo(string message, string title = null, bool cancelButton = false)
        {
            return Show(message, title, cancelButton ? MessageBoxButtons.OKCancel : MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        public static DialogResult ShowQuestion(string message, string title = null,
            MessageBoxIcon questionIcon = MessageBoxIcon.Question)
        {
            return Show(message, title, MessageBoxButtons.YesNo, questionIcon);
        }

        public static DialogResult ShowWarning(string message, string title = null)
        {
            return Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private static DialogResult Show(string message, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            title ??= "WinDynamicDesktop";
            Func<DialogResult> show = () => new MessageWindow(message, title, buttons, icon).ShowDialog();

            if (App.Queue?.HasThreadAccess == true)
            {
                return show();
            }

            // The core also shows messages from background threads
            var completion = new TaskCompletionSource<DialogResult>();
            bool isQueued = App.Queue?.TryEnqueue(() =>
            {
                try
                {
                    completion.SetResult(show());
                }
                catch (Exception exc)
                {
                    completion.SetException(exc);
                }
            }) ?? false;
            return isQueued ? completion.Task.GetAwaiter().GetResult() :
                MessageBox.Show(message, title, buttons, icon);  // WinUI isn't running yet, or has already stopped
        }

        private partial class MessageWindow : FluentWindow
        {
            public MessageWindow(string message, string title, MessageBoxButtons buttons, MessageBoxIcon icon)
            {
                Title = title;

                (string glyph, string brush) = icon switch
                {
                    MessageBoxIcon.Error => ("\uEA39", "SystemFillColorCriticalBrush"),
                    MessageBoxIcon.Warning => ("\uE7BA", "SystemFillColorCautionBrush"),
                    MessageBoxIcon.Question => ("\uE9CE", "AccentTextFillColorPrimaryBrush"),
                    _ => ("\uE946", "AccentTextFillColorPrimaryBrush")
                };
                var iconView = new FontIcon
                {
                    Glyph = glyph,
                    FontSize = 24,
                    VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Top,
                    Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources[brush]
                };
                var text = new TextBlock
                {
                    Text = message.Replace("\t", "    "),
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true
                };
                Grid.SetColumn(text, 1);

                var buttonPanel = new StackPanel
                {
                    Orientation = Microsoft.UI.Xaml.Controls.Orientation.Horizontal,
                    HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Right,
                    Spacing = 8
                };
                Grid.SetRow(buttonPanel, 1);
                Grid.SetColumnSpan(buttonPanel, 2);
                if (buttons == MessageBoxButtons.YesNo)
                {
                    AddButton(buttonPanel, _("Yes"), DialogResult.Yes, true);
                    AddButton(buttonPanel, _("No"), DialogResult.No, false);
                }
                else
                {
                    AddButton(buttonPanel, _("OK"), DialogResult.OK, true);
                    if (buttons == MessageBoxButtons.OKCancel)
                    {
                        AddButton(buttonPanel, _("Cancel"), DialogResult.Cancel, false);
                    }
                }

                var root = new Grid { Padding = new Thickness(24), ColumnSpacing = 16, RowSpacing = 24 };
                root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                root.ColumnDefinitions.Add(new ColumnDefinition());
                root.RowDefinitions.Add(new RowDefinition());
                root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                root.Children.Add(iconView);
                root.Children.Add(text);
                root.Children.Add(buttonPanel);
                AddEscapeKey(root);
                Content = root;
                SizeToContent(root, 480);
            }

            private void AddButton(StackPanel panel, string text, DialogResult result, bool isDefault)
            {
                var button = new Microsoft.UI.Xaml.Controls.Button { Content = text, MinWidth = 96 };
                button.Click += (sender, e) =>
                {
                    DialogResult = result;
                    Close();
                };
                if (isDefault)
                {
                    button.Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["AccentButtonStyle"];
                    button.Loaded += (sender, e) => button.Focus(FocusState.Programmatic);
                }
                panel.Children.Add(button);
            }
        }
    }
}
