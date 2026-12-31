// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using System;

namespace WinDynamicDesktop
{
    public partial class App : Application
    {
        // Null until WinUI has started, which tells MessageDialog to fall back to a plain message box
        public static DispatcherQueue Queue { get; private set; }

        private readonly Action runMessageLoop;

        public App(Action runMessageLoop)
        {
            this.runMessageLoop = runMessageLoop;
            InitializeComponent();
            UnhandledException += (sender, e) =>
            {
                e.Handled = true;
                LoggingHandler.LogError(e.Exception);
            };
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            // This is a tray app, so closing the last window must not end it
            DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
            Queue = DispatcherQueue.GetForCurrentThread();

            // The core relies on the WinForms message loop (Application.Exit, ApplicationExit, NotifyIcon), so run it
            // on the WinUI thread once launch has finished. It keeps dispatching XAML messages as well.
            Queue.TryEnqueue(() =>
            {
                runMessageLoop();
                Queue = null;
                Exit();
            });
        }
    }
}
