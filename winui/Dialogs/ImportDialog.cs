// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using WinDynamicDesktop.COM;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    /// <summary>Import progress, shown inside the Select Theme window.</summary>
    public partial class ImportDialog : ContentDialog
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;

        private readonly FluentWindow owner;
        private readonly TextBlock label = new TextBlock { TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap };
        private readonly ProgressBar progressBar = new ProgressBar { Width = 360 };
        private readonly TaskCompletionSource opened = new TaskCompletionSource();
        public bool thumbnailsLoaded = false;

        public ImportDialog(FluentWindow owner)
        {
            this.owner = owner;
            Content = new StackPanel { Spacing = 16, Children = { label, progressBar } };
            Opened += (sender, e) => opened.TrySetResult();
            Closing += (sender, e) => e.Cancel = !thumbnailsLoaded;  // Ignore the Escape key
        }

        // These two are what ThemeDialogUtils.LoadImportedThemes expects
        public void Invoke(Action action) => owner.Invoke(action);
        public void Close() => Hide();

        public async Task RunAsync(List<string> themePaths, Func<Task> loadThumbnails)
        {
            var queue = new Queue<string>(themePaths);
            int jobCount = queue.Count;
            int doneCount = 0;

            ThemeManager.importMode = true;
            ThemeLoader.taskbarHandle = owner.Handle;
            var dialogTask = ShowAsync();
            await opened.Task;

            try
            {
                while (true)
                {
                    // More files may have been opened with the app since the import began
                    jobCount += ThemeManager.importPaths.Count;
                    ThemeManager.importPaths.ForEach(queue.Enqueue);
                    ThemeManager.importPaths.Clear();
                    progressBar.Value = 100 * doneCount / jobCount;
                    TaskbarProgress.SetValue(owner.Handle, progressBar.Value, 100);
                    if (!queue.TryDequeue(out string themePath))
                    {
                        break;
                    }

                    label.Text = string.Format(_("Importing theme from {0}..."), Path.GetFileName(themePath));
                    ThemeResult result = await Task.Run(() => ThemeManager.ImportTheme(themePath));
                    result.Match(ThemeLoader.HandleError, ThemeManager.importedThemes.Add);
                    doneCount++;
                }

                label.Text = _("Generating thumbnails, please wait...");
                await loadThumbnails();
            }
            finally
            {
                ThemeManager.importMode = false;
                ThemeLoader.taskbarHandle = IntPtr.Zero;
                TaskbarProgress.SetState(owner.Handle, TaskbarProgress.TaskbarStates.NoProgress);
                thumbnailsLoaded = true;
                Hide();
                await dialogTask;
            }
        }
    }
}
