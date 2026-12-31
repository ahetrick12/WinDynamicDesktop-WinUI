// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinDynamicDesktop.Hosting
{
    /// <summary>Shows the tray menu as a WinUI flyout. A flyout needs a window, so an invisible one hosts it.</summary>
    internal class TrayFlyout
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_LAYERED = 0x80000;
        private const uint LWA_ALPHA = 2;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        private readonly ContextMenuStrip menu;
        private readonly Window window = new Window();
        private readonly Microsoft.UI.Xaml.Controls.Grid root = new Microsoft.UI.Xaml.Controls.Grid();
        private readonly MenuFlyout flyout = new MenuFlyout();
        private readonly IntPtr handle;

        public static TrayFlyout Attach(NotifyIcon notifyIcon)
        {
            var tray = new TrayFlyout(notifyIcon.ContextMenuStrip);
            notifyIcon.ContextMenuStrip = null;  // Stops WinForms from showing its own menu
            notifyIcon.MouseUp += (sender, e) =>
            {
                if (e.Button is MouseButtons.Left or MouseButtons.Right)
                {
                    tray.Show(Cursor.Position);
                }
            };
            return tray;
        }

        private TrayFlyout(ContextMenuStrip menu)
        {
            this.menu = menu;
            window.Content = root;
            handle = WinRT.Interop.WindowNative.GetWindowHandle(window);

            var presenter = OverlappedPresenter.CreateForContextMenu();
            presenter.IsAlwaysOnTop = true;
            window.AppWindow.SetPresenter(presenter);
            window.AppWindow.IsShownInSwitchers = false;
            SetWindowLong(handle, GWL_EXSTYLE,
                GetWindowLong(handle, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_LAYERED);
            SetLayeredWindowAttributes(handle, 0, 0, LWA_ALPHA);

            flyout.ShouldConstrainToRootBounds = false;
            flyout.Closed += (sender, e) => window.AppWindow?.Hide();  // Null once the app is exiting
        }

        public void Show(System.Drawing.Point position)
        {
            MenuBuilder.Fill(flyout.Items, menu.Items);
            window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(position.X, position.Y, 1, 1));
            window.Activate();
            SetForegroundWindow(handle);  // Needed for the menu to close when clicking elsewhere

            if (root.IsLoaded)
            {
                ShowFlyout();
            }
            else
            {
                root.Loaded += OnFirstLoaded;
            }
        }

        private void OnFirstLoaded(object sender, RoutedEventArgs e)
        {
            root.Loaded -= OnFirstLoaded;
            ShowFlyout();
        }

        private void ShowFlyout()
        {
            flyout.ShowAt(root, new FlyoutShowOptions { Placement = FlyoutPlacementMode.TopEdgeAlignedLeft });
        }
    }
}
