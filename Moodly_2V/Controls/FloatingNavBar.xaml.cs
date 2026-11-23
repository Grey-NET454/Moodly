using System;
using Microsoft.Maui.Controls;
using Moodly_2V.Services;

namespace Moodly_2V.Controls
{
    public partial class FloatingNavBar : ContentView
    {
        bool _entrancePlayed;

        public FloatingNavBar()
        {
            InitializeComponent();

            // Squeeze/spring/hover feedback on all four buttons.
            Motion.AttachPressFeedbackInTree(this);

            Loaded += OnDockLoaded;
            Unloaded += OnDockUnloaded;

            try
            {
                Shell.Current.Navigated += Current_Navigated;
            }
            catch { }

            UpdateActiveByRoute();
        }

        // The dock slides in when its page enters the visual tree, then starts idling.
        private async void OnDockLoaded(object sender, EventArgs e)
        {
            if (_entrancePlayed) return;
            _entrancePlayed = true;

            Motion.StopFloat(Dock);
            await Motion.SlideInAsync(Dock);
            Motion.StartFloat(Dock);
        }

        private void OnDockUnloaded(object sender, EventArgs e)
        {
            _entrancePlayed = false;
            Motion.StopFloat(Dock);
        }

        private void Current_Navigated(object sender, ShellNavigatedEventArgs e)
            => UpdateActiveByRoute();

        private void UpdateActiveByRoute()
        {
            try
            {
                var loc = Shell.Current.CurrentState?.Location?.ToString() ?? string.Empty;
                SetActive(loc.Contains("main"), loc.Contains("entries"), loc.Contains("bot"), loc.Contains("settings"));
            }
            catch { }
        }

        private void SetActive(bool home, bool entries, bool bot, bool settings)
        {
            HomeBtn.Opacity = home ? 1.0 : 0.65;
            EntriesBtn.Opacity = entries ? 1.0 : 0.65;
            BotBtn.Opacity = bot ? 1.0 : 0.65;
            SettingsBtn.Opacity = settings ? 1.0 : 0.65;

            // Theme-aware active background
            Theme.BindColor(HomeBtn, VisualElement.BackgroundColorProperty,
                home ? Theme.AccentSoftLight : Color.FromArgb("#F9FAFB"),
                home ? Theme.AccentSoftDark : Color.FromArgb("#121A2B"));
            Theme.BindColor(EntriesBtn, VisualElement.BackgroundColorProperty,
                entries ? Theme.AccentSoftLight : Color.FromArgb("#F9FAFB"),
                entries ? Theme.AccentSoftDark : Color.FromArgb("#121A2B"));
            Theme.BindColor(BotBtn, VisualElement.BackgroundColorProperty,
                bot ? Theme.AccentSoftLight : Color.FromArgb("#F9FAFB"),
                bot ? Theme.AccentSoftDark : Color.FromArgb("#121A2B"));
            Theme.BindColor(SettingsBtn, VisualElement.BackgroundColorProperty,
                settings ? Theme.AccentSoftLight : Color.FromArgb("#F9FAFB"),
                settings ? Theme.AccentSoftDark : Color.FromArgb("#121A2B"));
        }

        private async void HomeBtn_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            await NavigateAndSet("//main");
        }

        private async void EntriesBtn_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            await NavigateAndSet("//entries");
        }

        private async void BotBtn_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            await NavigateAndSet("//bot");
        }

        private async void SettingsBtn_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            await NavigateAndSet("//settings");
        }

        private async System.Threading.Tasks.Task NavigateAndSet(string route)
        {
            await Shell.Current.GoToAsync(route);
            UpdateActiveByRoute();
        }
    }
}
