// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WinDynamicDesktop.Hosting
{
    /// <summary>
    /// A WinUI window with the parts of the WinForms <see cref="Form"/> API that the core uses, so that the core can
    /// open and close these windows without being changed.
    /// </summary>
    public partial class FluentWindow : Window, IWin32Window
    {
        private const int GWLP_HWNDPARENT = -8;

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr hwnd, bool enable);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern IntPtr SetWindowLong(IntPtr hwnd, int index, IntPtr value);

        private static readonly List<FluentWindow> openWindows = new List<FluentWindow>();

        public event FormClosedEventHandler FormClosed;

        public IntPtr Handle { get; }
        public DialogResult DialogResult { get; set; } = DialogResult.Cancel;
        public double Scale => GetDpiForWindow(Handle) / 96d;
        private bool isClosed;

        public FluentWindow()
        {
            Handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
            SystemBackdrop = new MicaBackdrop();
            AppWindow.SetIcon(Path.Combine(System.AppContext.BaseDirectory, "WinDynamicDesktop.ico"));
            AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
            AppWindow.Closing += (sender, e) =>
            {
                e.Cancel = true;
                RequestClose();
            };
            Closed += (sender, e) => HandleClosed();
        }

        /// <summary>Sets the size in effective pixels and centers the window on its display.</summary>
        protected void SetSize(double width, double height, bool resizable = false)
        {
            var presenter = (OverlappedPresenter)AppWindow.Presenter;
            presenter.IsResizable = resizable;
            presenter.IsMaximizable = resizable;
            presenter.IsMinimizable = resizable;

            var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            int pixelWidth = Math.Min((int)(width * Scale), workArea.Width);
            int pixelHeight = Math.Min((int)(height * Scale), workArea.Height);
            AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
                workArea.X + (workArea.Width - pixelWidth) / 2, workArea.Y + (workArea.Height - pixelHeight) / 2,
                pixelWidth, pixelHeight));
        }

        /// <summary>Fits the height to the content, for dialogs whose text varies with the language.</summary>
        protected void SizeToContent(FrameworkElement content, double width)
        {
            SetSize(width, 200);
            content.Loaded += (sender, e) =>
            {
                double chromeWidth = (AppWindow.Size.Width - AppWindow.ClientSize.Width) / Scale;
                double chromeHeight = (AppWindow.Size.Height - AppWindow.ClientSize.Height) / Scale;
                content.Measure(new Windows.Foundation.Size(width - chromeWidth, double.PositiveInfinity));
                SetSize(width, Math.Ceiling(content.DesiredSize.Height + chromeHeight));
            };
        }

        protected void AddEscapeKey(UIElement content)
        {
            var accelerator = new KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape };
            accelerator.Invoked += (sender, e) =>
            {
                e.Handled = true;
                RequestClose();
            };
            content.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
            content.KeyboardAccelerators.Add(accelerator);
        }

        public void Show()
        {
            if (!openWindows.Contains(this))
            {
                openWindows.Add(this);
            }
            Activate();
            SetForegroundWindow(Handle);
        }

        public void BringToFront()
        {
            if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            {
                presenter.Restore();
            }
            Activate();
            SetForegroundWindow(Handle);
        }

        /// <summary>Shows the window and blocks until it is closed, while the app keeps processing messages.</summary>
        public DialogResult ShowDialog()
        {
            FluentWindow[] others = openWindows.Where(w => w != this).ToArray();
            FluentWindow owner = others.LastOrDefault();
            if (owner != null)
            {
                if (IntPtr.Size == 8)
                {
                    SetWindowLongPtr(Handle, GWLP_HWNDPARENT, owner.Handle);
                }
                else
                {
                    SetWindowLong(Handle, GWLP_HWNDPARENT, owner.Handle);
                }
            }

            // Leave windows alone that an outer dialog has already disabled
            FluentWindow[] disabled = others.Where(w => !EnableWindow(w.Handle, false)).ToArray();
            closing = () =>
            {
                foreach (FluentWindow window in disabled.Where(w => !w.isClosed))
                {
                    EnableWindow(window.Handle, true);
                }
            };

            Show();
            MessageLoop.RunUntil(() => isClosed);
            return DialogResult;
        }

        private Action closing;

        /// <summary>
        /// Closes the window once the current event has finished. Use this in XAML event handlers: closing can ask a
        /// question, and XAML doesn't handle input reliably in a dialog that blocks one of its event handlers.
        /// </summary>
        protected void RequestClose()
        {
            DispatcherQueue.TryEnqueue(Close);
        }

        public new void Close()
        {
            if (isClosed)
            {
                return;
            }

            var args = new FormClosingEventArgs(CloseReason.UserClosing, false);
            OnFormClosing(args);
            if (!args.Cancel)
            {
                closing?.Invoke();  // Enable the owner first, or Windows activates some other app
                base.Close();
            }
        }

        protected virtual void OnFormClosing(FormClosingEventArgs e) { }

        public void Invoke(Action action)
        {
            if (DispatcherQueue.HasThreadAccess)
            {
                action();
                return;
            }

            var completion = new TaskCompletionSource();
            DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    action();
                    completion.SetResult();
                }
                catch (Exception exc)
                {
                    completion.SetException(exc);
                }
            });
            completion.Task.GetAwaiter().GetResult();
        }

        private void HandleClosed()
        {
            if (isClosed)
            {
                return;
            }
            isClosed = true;
            openWindows.Remove(this);
            FormClosed?.Invoke(this, new FormClosedEventArgs(CloseReason.UserClosing));
        }
    }
}
