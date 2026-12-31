// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using HttpProgress;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using WinDynamicDesktop.COM;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    /// <summary>Download progress, shown inside the Select Theme window.</summary>
    public partial class DownloadDialog : ContentDialog
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;
        private static readonly TimeSpan inactiveTimeout = TimeSpan.FromSeconds(10);

        private readonly FluentWindow owner;
        private readonly TextBlock label = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly ComboBox mirrorList = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly ProgressBar progressBar = new ProgressBar { Width = 360 };
        private readonly TextBlock sizeText = new TextBlock();
        private readonly TextBlock speedText = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right };
        private readonly TaskCompletionSource opened = new TaskCompletionSource();

        private Uri[] uris;
        private int uriIndex;
        private bool isSwitching;
        private bool isCanceled;
        private bool isFinished;
        private bool isExtracting;
        private CancellationTokenSource tokenSource;
        private double lastUpdateTime;

        public DownloadDialog(FluentWindow owner)
        {
            this.owner = owner;
            Content = new StackPanel
            {
                Spacing = 12,
                Children = { label, mirrorList, progressBar, new Grid { Children = { sizeText, speedText } } }
            };
            CloseButtonText = _("Cancel");
            Opened += (sender, e) => opened.TrySetResult();
            Closing += OnClosing;
            mirrorList.SelectionChanged += OnMirrorChanged;
        }

        /// <summary>Downloads and installs the theme. Returns false if that failed or was canceled.</summary>
        internal async Task<bool> RunAsync(ThemeConfig theme)
        {
            uris = DefaultThemes.GetThemeUriList(theme.themeId);
            label.Text = string.Format(_("Downloading images for '{0}'..."), ThemeManager.GetThemeName(theme));
            mirrorList.ItemsSource = uris.Select(uri => uri.Host).ToList();
            mirrorList.Visibility = uris.Length > 1 ? Visibility.Visible : Visibility.Collapsed;

            string zipPath = Path.Combine("themes", theme.themeId + ".zip");
            ThemeManager.downloadMode = true;
            ThemeLoader.taskbarHandle = owner.Handle;
            var dialogTask = ShowAsync();
            await opened.Task;

            try
            {
                if (!await DownloadFromAnyMirror(theme, zipPath))
                {
                    return false;
                }

                isExtracting = true;
                CloseButtonText = "";
                ThemeResult result = await Task.Run(() => ThemeLoader.ExtractTheme(zipPath, theme.themeId));
                return result.Match(error =>
                {
                    ThemeLoader.HandleError(error);
                    return false;
                }, newTheme =>
                {
                    int themeIndex = ThemeManager.themeSettings.FindIndex(t => t.themeId == newTheme.themeId);
                    ThemeManager.themeSettings[themeIndex] = newTheme;
                    return true;
                });
            }
            finally
            {
                ThemeManager.downloadMode = false;
                ThemeLoader.taskbarHandle = IntPtr.Zero;
                TaskbarProgress.SetState(owner.Handle, TaskbarProgress.TaskbarStates.NoProgress);
                isFinished = true;
                Hide();
                await dialogTask;

                try
                {
                    File.Delete(zipPath);
                }
                catch (Exception exc) when (exc is IOException or UnauthorizedAccessException) { /* Do nothing */ }
            }
        }

        private async Task<bool> DownloadFromAnyMirror(ThemeConfig theme, string zipPath)
        {
            uriIndex = 0;
            while (true)
            {
                while (uriIndex < uris.Length)
                {
                    mirrorList.SelectedIndex = uriIndex;
                    isSwitching = false;
                    if (await TryDownload(uris[uriIndex], zipPath))
                    {
                        return true;
                    }
                    if (isCanceled)
                    {
                        return false;
                    }
                    uriIndex = isSwitching ? mirrorList.SelectedIndex : uriIndex + 1;
                }

                bool shouldRetry = ThemeLoader.PromptDialog(string.Format(_("Failed to " +
                    "download images for the '{0}' theme. Do you want to try again?"), theme.themeId));
                if (!shouldRetry)
                {
                    ThemeLoader.HandleError(new FailedToDownloadImages(theme.themeId));
                    return false;
                }
                uriIndex = 0;
            }
        }

        private async Task<bool> TryDownload(Uri uri, string zipPath)
        {
            UpdateProgress(0);
            lastUpdateTime = 0;
            tokenSource = new CancellationTokenSource(inactiveTimeout);
            var progress = new Progress<ICopyProgress>(OnProgress);

            try
            {
                using var httpClient = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                using (FileStream stream = File.Create(zipPath))
                {
                    HttpResponseMessage response = await httpClient.GetAsync(uri.ToString(), stream, progress,
                        tokenSource.Token);
                    if (!response.IsSuccessStatusCode)
                    {
                        return false;
                    }
                }

                // Handle case where HTML page gets downloaded instead of ZIP
                return new FileInfo(zipPath).Length > 1e6;
            }
            catch (Exception exc) when (exc is OperationCanceledException or HttpRequestException or IOException)
            {
                LoggingHandler.LogMessage("Failed to download '{0}': {1}", uri.ToString(), exc.Message);
                return false;
            }
        }

        private void OnProgress(ICopyProgress e)
        {
            if (isFinished || isExtracting || tokenSource.IsCancellationRequested)
            {
                return;
            }

            tokenSource.CancelAfter(inactiveTimeout);  // Restart the countdown
            if (e.TransferTime.TotalMilliseconds < lastUpdateTime + 200)
            {
                return;
            }
            lastUpdateTime = e.TransferTime.TotalMilliseconds;

            UpdateProgress((int)(e.PercentComplete * 100));
            double kilobytesPerSecond = e.BytesPerSecond / 1024d;
            speedText.Text = kilobytesPerSecond < 1024 ?
                string.Format(_("{0} KB/s"), kilobytesPerSecond.ToString("0.#")) :
                string.Format(_("{0} MB/s"), (kilobytesPerSecond / 1024d).ToString("0.#"));
            sizeText.Text = string.Format(_("{0} MB of {1} MB"),
                (e.BytesTransferred / 1024d / 1024d).ToString("0.#"),
                (e.ExpectedBytes / 1024d / 1024d).ToString("0.#"));
        }

        private void UpdateProgress(int percentage)
        {
            progressBar.Value = percentage;
            TaskbarProgress.SetValue(owner.Handle, percentage, 100);
        }

        private void OnMirrorChanged(object sender, SelectionChangedEventArgs e)
        {
            if (tokenSource != null && mirrorList.SelectedIndex != uriIndex)
            {
                isSwitching = true;
                tokenSource.Cancel();
            }
        }

        // Stay open until the download has actually stopped, which RunAsync takes care of
        private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs e)
        {
            if (!isFinished)
            {
                e.Cancel = true;
                if (!isExtracting)
                {
                    isCanceled = true;
                    tokenSource?.Cancel();
                }
            }
        }
    }
}
