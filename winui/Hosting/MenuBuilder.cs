// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml.Controls;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinDynamicDesktop.Hosting
{
    /// <summary>
    /// Turns the core's WinForms menu items into WinUI ones. The WinForms items are never shown, but they stay the
    /// source of truth for text, state and click handlers, so items added upstream appear here without extra work.
    /// </summary>
    internal static class MenuBuilder
    {
        public static void Fill(IList<MenuFlyoutItemBase> target, IEnumerable source)
        {
            target.Clear();
            foreach (ToolStripItem item in source)
            {
                target.Add(Convert(item));
            }
        }

        private static MenuFlyoutItemBase Convert(ToolStripItem item)
        {
            if (item is ToolStripSeparator)
            {
                return new MenuFlyoutSeparator();
            }

            if (item is ToolStripMenuItem { HasDropDownItems: true } parent)
            {
                var subItem = new MenuFlyoutSubItem { Text = GetText(item), IsEnabled = item.Enabled };
                Fill(subItem.Items, parent.DropDownItems);
                return subItem;
            }

            MenuFlyoutItem menuItem = item is ToolStripMenuItem { Checked: true } ?
                new ToggleMenuFlyoutItem { IsChecked = true } : new MenuFlyoutItem();
            menuItem.Text = GetText(item);
            menuItem.IsEnabled = item.Enabled;
            menuItem.Click += async (sender, e) =>
            {
                await Task.Yield();  // Leave the XAML event handler, since the item can open a dialog
                item.PerformClick();
            };
            return menuItem;
        }

        // "&" marks the access key in WinForms, and "&&" is a literal ampersand
        private static string GetText(ToolStripItem item)
        {
            return item.Text.Replace("&&", "\0").Replace("&", "").Replace('\0', '&');
        }
    }
}
