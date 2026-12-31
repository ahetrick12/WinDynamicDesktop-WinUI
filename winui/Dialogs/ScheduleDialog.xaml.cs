// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinDynamicDesktop.Hosting;

namespace WinDynamicDesktop
{
    public sealed partial class ScheduleDialog : FluentWindow
    {
        private static readonly Func<string, string> _ = Localization.GetTranslation;
        private bool hasLocationPermission = false;
        private bool isBusy = false;
        private readonly bool isLoaded = false;

        public ScheduleDialog()
        {
            InitializeComponent();

            locationBox.Text = JsonConfig.settings.location ?? "";
            if (JsonConfig.settings.sunriseTime != null && JsonConfig.settings.sunsetTime != null)
            {
                sunriseTimePicker.SelectedTime = ParseTime(JsonConfig.settings.sunriseTime);
                sunsetTimePicker.SelectedTime = ParseTime(JsonConfig.settings.sunsetTime);
            }
            else
            {
                sunriseTimePicker.SelectedTime = TimeSpan.FromHours(6);
                sunsetTimePicker.SelectedTime = TimeSpan.FromHours(18);
            }
            if (JsonConfig.settings.sunriseSunsetDuration > 0)
            {
                sunriseSunsetDurationBox.Value = JsonConfig.settings.sunriseSunsetDuration;
            }

            // Searching for a city needs an API key, which upstream doesn't share. Without one, leave it out.
            bool canSearchCity = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOCATIONIQ_API_KEY"));
            citySearchCard.Visibility = canSearchCity ? Visibility.Visible : Visibility.Collapsed;

            // Windows location is selected by default
            radioButton1.IsChecked = canSearchCity && JsonConfig.settings.locationMode == 0 &&
                JsonConfig.settings.location != null;
            radioButton3.IsChecked = JsonConfig.settings.locationMode < 0;
            isLoaded = true;
            UpdateGuiState();
            CheckInitialPermission();

            AddEscapeKey(root);
            SizeToContent(root, 640);
        }

        // Called by the core once the location that was entered has been confirmed
        public void HandleScheduleChange()
        {
            AppContext.scheduler.Run();
            Close();
        }

        private static TimeSpan ParseTime(string time)
        {
            return DateTime.ParseExact(time, "T", CultureInfo.InvariantCulture).TimeOfDay;
        }

        private static string FormatTime(TimeSpan time)
        {
            return DateTime.Today.Add(time).ToString("T", CultureInfo.InvariantCulture);
        }

        // Windows may ask the user for consent here, so don't block the window while waiting
        private async void CheckInitialPermission()
        {
            hasLocationPermission = await Task.Run(UwpLocation.HasAccess);
            UpdateGuiState();
        }

        private void UpdateGuiState()
        {
            bool useLocation = radioButton1.IsChecked == true;
            bool useService = radioButton2.IsChecked == true;
            bool useTimes = radioButton3.IsChecked == true;

            locationBox.IsEnabled = useLocation;
            grantPermissionButton.IsEnabled = useService;
            checkPermissionButton.IsEnabled = useService;
            sunriseTimePicker.IsEnabled = useTimes;
            sunsetTimePicker.IsEnabled = useTimes;
            sunriseSunsetDurationBox.IsEnabled = useTimes;

            if (hasLocationPermission)
            {
                SetPermissionText(_("✓ Location access allowed"), "SystemFillColorSuccessBrush");
            }
            else
            {
                SetPermissionText(_("Click below to grant permission to access location"),
                    "TextFillColorSecondaryBrush");
            }

            // Upstream limits the pickers so that sunset is at least an hour after sunrise
            bool isTimeValid = sunriseTimePicker.SelectedTime.HasValue && sunsetTimePicker.SelectedTime.HasValue &&
                sunsetTimePicker.SelectedTime - sunriseTimePicker.SelectedTime >= TimeSpan.FromHours(1);
            okButton.IsEnabled = !isBusy && ((useLocation && locationBox.Text.Length > 0) ||
                (useService && hasLocationPermission) || (useTimes && isTimeValid));
        }

        private void UpdateLocationState()
        {
            UpdateGuiState();
            if (!hasLocationPermission)
            {
                SetPermissionText(_("✗ Location access denied"), "SystemFillColorCriticalBrush");
            }
        }

        private void SetPermissionText(string text, string brush)
        {
            locationPermissionLabel.Text = text;
            locationPermissionLabel.Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources[brush];
        }

        private void OnInputValueChanged(object sender, RoutedEventArgs e)
        {
            if (isLoaded)
            {
                UpdateGuiState();
            }
        }

        private void OnTimeChanged(TimePicker sender, TimePickerSelectedValueChangedEventArgs e)
        {
            if (isLoaded)
            {
                UpdateGuiState();
            }
        }

        private async void grantPermissionButton_Click(object sender, RoutedEventArgs e)
        {
            UpdateLocationState();
            await UwpLocation.RequestAccess();
        }

        private async void checkPermissionButton_Click(object sender, RoutedEventArgs e)
        {
            hasLocationPermission = await Task.Run(UwpLocation.HasAccess);
            UpdateLocationState();
        }

        private async void okButton_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true);
            await Task.Yield();  // Leave the XAML event handler, since this can show a message
            JsonConfig.settings.locationMode = radioButton2.IsChecked == true ? 1 :
                (radioButton3.IsChecked == true ? -1 : 0);

            try
            {
                if (radioButton1.IsChecked == true)
                {
                    await LocationManager.FetchLocationData(locationBox.Text, this);
                }
                else if (radioButton2.IsChecked == true)
                {
                    if (await UwpLocation.UpdateGeoposition())
                    {
                        HandleScheduleChange();
                    }
                    else
                    {
                        hasLocationPermission = await Task.Run(UwpLocation.HasAccess);
                        UpdateLocationState();
                        MessageDialog.ShowWarning(string.Format(
                            _("Failed to get location from Windows location service:\n\n{0}"),
                            UwpLocation.lastUpdateError.ToString()), _("Error"));
                    }
                }
                else
                {
                    JsonConfig.settings.sunriseTime = FormatTime(sunriseTimePicker.SelectedTime.Value);
                    JsonConfig.settings.sunsetTime = FormatTime(sunsetTimePicker.SelectedTime.Value);
                    JsonConfig.settings.sunriseSunsetDuration = double.IsNaN(sunriseSunsetDurationBox.Value) ? 120 :
                        (int)sunriseSunsetDurationBox.Value;
                    // Upstream only closes here, which leaves the old times in effect until the next update
                    HandleScheduleChange();
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool value)
        {
            isBusy = value;
            busyRing.IsActive = value;
            UpdateGuiState();
        }

        private void cancelButton_Click(object sender, RoutedEventArgs e)
        {
            RequestClose();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!LaunchSequence.IsLocationReady())
            {
                DialogResult result = MessageDialog.ShowQuestion(_("WinDynamicDesktop cannot display wallpapers " +
                    "until you have entered a valid location, so that it can calculate sunrise and sunset times for " +
                    "your location. Are you sure you want to cancel and quit the program?"), _("Question"),
                    MessageBoxIcon.Warning);

                if (result == DialogResult.Yes)
                {
                    Environment.Exit(0);
                }
                else
                {
                    e.Cancel = true;
                }
            }
        }
    }
}
