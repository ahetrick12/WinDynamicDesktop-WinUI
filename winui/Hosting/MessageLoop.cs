// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinDynamicDesktop.Hosting
{
    /// <summary>
    /// Lets XAML see messages before they are dispatched. Without this, Tab, Enter and accelerator keys don't work in
    /// WinUI windows, because the WinForms message loop knows nothing about them.
    /// </summary>
    internal class XamlMessageFilter : IMessageFilter
    {
        public bool PreFilterMessage(ref Message m)
        {
            var msg = new NativeMessage { hwnd = m.HWnd, message = (uint)m.Msg, wParam = m.WParam, lParam = m.LParam };
            return MessageLoop.ContentPreTranslateMessage(ref msg);
        }
    }

    internal static class MessageLoop
    {
        [DllImport("Microsoft.UI.Windowing.Core.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ContentPreTranslateMessage(ref NativeMessage msg);

        [DllImport("user32.dll", EntryPoint = "GetMessageW")]
        private static extern int GetMessage(out NativeMessage msg, IntPtr hwnd, uint min, uint max);

        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref NativeMessage msg);

        [DllImport("user32.dll", EntryPoint = "DispatchMessageW")]
        private static extern IntPtr DispatchMessage(ref NativeMessage msg);

        [DllImport("user32.dll")]
        private static extern void PostQuitMessage(int exitCode);

        /// <summary>
        /// Processes messages until <paramref name="isFinished"/> returns true. The core expects dialogs that block
        /// and return a result, which WinUI doesn't offer.
        /// </summary>
        public static void RunUntil(Func<bool> isFinished)
        {
            while (!isFinished())
            {
                int result = GetMessage(out NativeMessage msg, IntPtr.Zero, 0, 0);
                if (result == 0)
                {
                    PostQuitMessage((int)msg.wParam);  // Pass WM_QUIT on to the outer loop
                    return;
                }
                if (result < 0)
                {
                    return;
                }

                if (!ContentPreTranslateMessage(ref msg))
                {
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeMessage
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public Point pt;
    }
}
