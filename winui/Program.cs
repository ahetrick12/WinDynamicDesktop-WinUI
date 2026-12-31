// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.ThreadException += (sender, e) => LoggingHandler.LogError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
                LoggingHandler.LogError(e.ExceptionObject as Exception);
            Directory.SetCurrentDirectory(FindCwd());
            Exception importError = StoreAppImporter.ImportOnFirstRun();
            LoadDotEnv();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetColorMode(SystemColorMode.System);

            WinRT.ComWrappersSupport.InitializeComWrappers();
            Microsoft.UI.Xaml.Application.Start(p =>
            {
                SynchronizationContext.SetSynchronizationContext(
                    new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(
                        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()));
                _ = new App(() => RunMessageLoop(args, importError));
            });
        }

        static void RunMessageLoop(string[] args, Exception importError)
        {
            Application.AddMessageFilter(new XamlMessageFilter());
            if (importError != null)
            {
                MessageDialog.ShowWarning("Your themes and settings couldn't be copied from the Microsoft Store " +
                    $"version of WinDynamicDesktop:\n\n{importError.Message}");
            }
            var context = new AppContext(args);
            TrayFlyout.Attach(AppContext.notifyIcon);
            Application.Run(context);
        }

        static string FindCwd()
        {
            // Settings and themes live outside the install folder so that rebuilding the app can't wipe them.
            // As in upstream, a .pth file next to the exe overrides the location.
            string cwd = Environment.GetEnvironmentVariable("WDD_DATA_DIR") ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinDynamicDesktop.WinUI");
            string pathFile = Path.Combine(Application.StartupPath, "WinDynamicDesktop.pth");

            if (UwpDesktop.IsRunningAsUwp())
            {
                cwd = UwpDesktop.GetHelper().GetLocalFolder();
            }
            else if (File.Exists(pathFile))
            {
                cwd = Environment.ExpandEnvironmentVariables(File.ReadAllText(pathFile).Trim());
            }

            Directory.CreateDirectory(cwd);
            return cwd;
        }

        static void LoadDotEnv()
        {
            string envText = Encoding.UTF8.GetString(Properties.Resources.DotEnv);
            string[] envLines = envText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (string line in envLines)
            {
                string[] parts = line.Split('=', 2, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length == 2)
                {
                    string rawValue = parts[1].StartsWith("base64:") ?
                        Encoding.UTF8.GetString(Convert.FromBase64String(parts[1].Substring(7))) : parts[1];
                    Environment.SetEnvironmentVariable(parts[0], rawValue);
                }
            }
        }
    }
}
