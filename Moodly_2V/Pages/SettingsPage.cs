using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Moodly_2V.Services;
using Moodly_2V.Services.Localization;

namespace Moodly_2V.Pages
{
    public class SettingsPage : ContentPage
    {
        private readonly Entry _nameEntry;
        private readonly Switch _darkThemeSwitch;
        private readonly Switch _musicSwitch;
        private readonly Switch _animationsSwitch;
        private readonly Border _languageCard;
        private readonly Label _titleLabel;
        private readonly Border _profileCard;
        private readonly Border _appearanceCard;
        private readonly Border _dataCard;
        private bool _suppressToggle;
        private bool _entrancePlayed;

        public SettingsPage()
        {
            Title = Loc.Tr("settings_title");
            Theme.ApplyPage(this);

            // ---- Profile ----
            _nameEntry = new Entry
            {
                Placeholder = Loc.Tr("ask_name"),
                Text = UserService.GetName(),
                MaxLength = 30
            };
            _nameEntry.Completed += (_, _) => SaveName();

            var saveBtn = Theme.PrimaryButton(Loc.Tr("save"));
            saveBtn.Clicked += (_, _) => { AudioService.PlayClick(); SaveName(); };

            var clearBtn = Theme.GhostButton(Loc.Tr("clear"));
            clearBtn.HorizontalOptions = LayoutOptions.Start;
            clearBtn.Clicked += async (_, _) =>
            {
                AudioService.PlayClick();
                UserService.ClearName();
                _nameEntry.Text = string.Empty;
                await this.DisplayAlert(Loc.Tr("done"), Loc.Tr("name_cleared"), Loc.Tr("ok"));
            };

            var nameButtons = new Grid { ColumnSpacing = 8 };
            nameButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            nameButtons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nameButtons.Add(saveBtn, 0, 0);
            nameButtons.Add(clearBtn, 1, 0);

            var profileBody = new VerticalStackLayout { Spacing = 10 };
            profileBody.Children.Add(Theme.SectionTitle(Loc.Tr("section_profile")));
            profileBody.Children.Add(Theme.Field(_nameEntry));
            profileBody.Children.Add(nameButtons);

            // ---- Appearance ----
            _darkThemeSwitch = new Switch
            {
                IsToggled = ThemeService.GetTheme() != "Light",
                VerticalOptions = LayoutOptions.Center,
                HorizontalOptions = LayoutOptions.End
            };
            Theme.StyleSwitch(_darkThemeSwitch);
            _darkThemeSwitch.Toggled += (_, e) =>
            {
                if (_suppressToggle) return;
                ThemeService.SetTheme(e.Value ? "Dark" : "Light");
            };

            var themeText = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            themeText.Children.Add(new Label { Text = Loc.Tr("dark_theme"), FontSize = 15 });
            themeText.Children.Add(Theme.Muted(Loc.Tr("dark_theme_hint"), 12));

            var themeRow = new Grid();
            themeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            themeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            themeRow.Add(themeText, 0, 0);
            themeRow.Add(_darkThemeSwitch, 1, 0);

            // ---- Music ----
            _musicSwitch = new Switch
            {
                IsToggled = AudioService.IsMusicOn,
                VerticalOptions = LayoutOptions.Center,
                HorizontalOptions = LayoutOptions.End
            };
            Theme.StyleSwitch(_musicSwitch);
            _musicSwitch.Toggled += async (_, e) =>
            {
                if (_suppressToggle) return;
                await AudioService.SetMusicOnAsync(e.Value);
            };

            var musicText = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            musicText.Children.Add(new Label { Text = Loc.Tr("background_music"), FontSize = 15 });
            musicText.Children.Add(Theme.Muted(Loc.Tr("background_music_hint"), 12));

            var musicRow = new Grid();
            musicRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            musicRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            musicRow.Add(musicText, 0, 0);
            musicRow.Add(_musicSwitch, 1, 0);

            // ---- Animations ----
            _animationsSwitch = new Switch
            {
                IsToggled = Motion.Enabled,
                VerticalOptions = LayoutOptions.Center,
                HorizontalOptions = LayoutOptions.End
            };
            Theme.StyleSwitch(_animationsSwitch);
            _animationsSwitch.Toggled += (_, e) =>
            {
                if (_suppressToggle) return;
                Motion.SetEnabled(e.Value);
            };

            var animationsText = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            animationsText.Children.Add(new Label { Text = Loc.Tr("animations"), FontSize = 15 });
            animationsText.Children.Add(Theme.Muted(Loc.Tr("animations_hint"), 12));

            var animationsRow = new Grid();
            animationsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            animationsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            animationsRow.Add(animationsText, 0, 0);
            animationsRow.Add(_animationsSwitch, 1, 0);

            var appearanceBody = new VerticalStackLayout { Spacing = 10 };
            appearanceBody.Children.Add(Theme.SectionTitle(Loc.Tr("section_appearance")));
            appearanceBody.Children.Add(themeRow);
            appearanceBody.Children.Add(musicRow);
            appearanceBody.Children.Add(animationsRow);

            // ---- Language ----
            var languageBody = new VerticalStackLayout { Spacing = 10 };
            languageBody.Children.Add(Theme.SectionTitle(Loc.Tr("section_language")));
            languageBody.Children.Add(BuildLanguageRow());
            languageBody.Children.Add(Theme.Muted(Loc.Tr("language_hint"), 12));

            // ---- Data ----
            var wipeBtn = Theme.DangerButton(Loc.Tr("delete_all_entries"));
            wipeBtn.HorizontalOptions = LayoutOptions.Start;
            wipeBtn.Clicked += async (_, _) =>
            {
                AudioService.PlayClick();
                bool confirmed = await this.DisplayAlert(
                    Loc.Tr("clear_history_title"),
                    Loc.Tr("clear_history_text"),
                    Loc.Tr("delete"), Loc.Tr("cancel"));
                if (!confirmed) return;

                await StorageService.ClearAllAsync();
                await this.DisplayAlert(Loc.Tr("done"), Loc.Tr("history_cleared"), Loc.Tr("ok"));
            };

            var dataBody = new VerticalStackLayout { Spacing = 10 };
            dataBody.Children.Add(Theme.SectionTitle(Loc.Tr("section_data")));
            dataBody.Children.Add(Theme.Muted(Loc.Tr("data_hint"), 13));
            dataBody.Children.Add(wipeBtn);

            // Explicit exit for mobile builds, where there is no ESC key.
            var exitBtn = Theme.GhostButton(Loc.Tr("exit_app"));
            exitBtn.HorizontalOptions = LayoutOptions.Start;
            exitBtn.Clicked += (_, _) =>
            {
                AudioService.PlayClick();
                Application.Current?.Quit();
            };
            dataBody.Children.Add(exitBtn);

            var version = Theme.Faint("Moodly 1.0", 12);
            version.HorizontalTextAlignment = TextAlignment.Center;
            version.Margin = new Thickness(0, 6, 0, 0);

            var stack = new VerticalStackLayout { Padding = new Thickness(20, 16, 20, 126), Spacing = 14 };
            _titleLabel = new Label
            {
                Text = Loc.Tr("settings_title"),
                FontSize = 24,
                FontAttributes = FontAttributes.Bold,
                Margin = new Thickness(0, 0, 0, 2)
            };
            stack.Children.Add(_titleLabel);
            _profileCard = Theme.Card(profileBody);
            _appearanceCard = Theme.Card(appearanceBody);
            _languageCard = Theme.Card(languageBody);
            _dataCard = Theme.Card(dataBody);
            stack.Children.Add(_profileCard);
            stack.Children.Add(_appearanceCard);
            stack.Children.Add(_languageCard);
            stack.Children.Add(_dataCard);
            stack.Children.Add(version);

            var scroll = new ScrollView { Content = stack.Centered() };

            // The dock floats over the scrollable content; the area around it stays transparent.
            var shell = new Grid
            {
                Children =
                {
                    Theme.Backdrop(),
                    scroll,
                    new Controls.FloatingNavBar()
                }
            };

            Content = shell;

            Motion.AttachPressFeedbackInTree(this);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();

            _suppressToggle = true;
            _darkThemeSwitch.IsToggled = ThemeService.GetTheme() != "Light";
            _musicSwitch.IsToggled = AudioService.IsMusicOn;
            _animationsSwitch.IsToggled = Motion.Enabled;
            if (string.IsNullOrEmpty(_nameEntry.Text))
                _nameEntry.Text = UserService.GetName();
            _suppressToggle = false;

            if (_entrancePlayed) return;
            _entrancePlayed = true;
            Motion.EnterCascade(new VisualElement[] { _titleLabel, _profileCard, _appearanceCard, _languageCard, _dataCard });
        }

        // ---- Language picker ----
        // Three flag chips with native names; the active language gets an accent ring.
        private View BuildLanguageRow()
        {
            var row = new HorizontalStackLayout { Spacing = 16, HorizontalOptions = LayoutOptions.Center };

            foreach (var (code, flag, nativeName) in Loc.Languages)
            {
                bool isSelected = code == Loc.Current;

                var flagImage = new Image
                {
                    Source = flag,
                    WidthRequest = 46,
                    HeightRequest = 46,
                    Aspect = Aspect.AspectFill,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center
                };

                var flagFrame = new Border
                {
                    WidthRequest = 54,
                    HeightRequest = 54,
                    Padding = 0,
                    StrokeThickness = isSelected ? 2 : 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 27 },
                    Content = flagImage,
                    HorizontalOptions = LayoutOptions.Center
                };
                if (isSelected)
                    Theme.BindColor(flagFrame, Border.StrokeProperty, Theme.Accent, Theme.Accent);
                else
                    Theme.BindColor(flagFrame, Border.StrokeProperty, Theme.LineLight, Theme.LineDark);

                var nameLabel = new Label
                {
                    Text = nativeName,
                    FontSize = 12,
                    FontAttributes = isSelected ? FontAttributes.Bold : FontAttributes.None,
                    HorizontalTextAlignment = TextAlignment.Center
                };
                if (!isSelected)
                    Theme.BindColor(nameLabel, Label.TextColorProperty, Theme.MutedLight, Theme.MutedDark);

                var cell = new VerticalStackLayout { Spacing = 6, WidthRequest = 90 };
                cell.Children.Add(flagFrame);
                cell.Children.Add(nameLabel);

                string capturedCode = code;
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => SwitchLanguage(capturedCode);
                cell.GestureRecognizers.Add(tap);

                row.Children.Add(cell);
            }

            return row;
        }

        private static void SwitchLanguage(string code)
        {
            if (code == Loc.Current) return;

            AudioService.PlayClick();
            Loc.SetLanguage(code);

            // Rebuild the whole app UI so every page picks up the new language,
            // then return the user to Settings where the switch happened.
            var window = Application.Current?.Windows.FirstOrDefault();
            if (window == null) return;

            var shell = new AppShell();
            window.Page = shell;
            _ = shell.GoToAsync("//settings");
        }

        private async void SaveName()
        {
            var value = _nameEntry.Text?.Trim() ?? string.Empty;
            if (value.Length == 0)
            {
                await this.DisplayAlert(Loc.Tr("empty_name_title"), Loc.Tr("empty_name_text"), Loc.Tr("ok"));
                return;
            }

            UserService.SetName(value);
            _nameEntry.Text = value;
            await this.DisplayAlert(Loc.Tr("saved_title"), Loc.TrFormat("hello_user", value), Loc.Tr("ok"));
        }
    }
}