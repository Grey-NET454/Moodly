using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Storage;
using Moodly_2V.Services;
using Moodly_2V.Services.Localization;
using Moodly_2V.Services.Mods;
using Moodly_2V.Services.Vizya;

namespace Moodly_2V.Pages
{
    public class SettingsPage : ContentPage
    {
        // TODO: замените на реальную страницу доната автора (Boosty, Buy Me a Coffee и т.п.).
        private const string DonateUrl = "https://www.buymeacoffee.com/moodly";

        private readonly Entry _nameEntry;
        private readonly Switch _darkThemeSwitch;
        private readonly Switch _musicSwitch;
        private readonly Switch _animationsSwitch;
        private readonly Border _languageCard;
        private readonly Border _chatCard;
        private readonly Border _modsCard;
        private readonly VerticalStackLayout _modsList;
        private readonly Border _supportCard;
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

            var avatarPreview = new Image
            {
                Source = UserAvatarService.CreateImageSource(),
                WidthRequest = 56,
                HeightRequest = 56,
                Aspect = Aspect.AspectFill
            };
            var avatarFrame = new Border
            {
                WidthRequest = 56,
                HeightRequest = 56,
                Padding = 0,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 28 },
                Content = avatarPreview
            };

            var avatarButtons = new HorizontalStackLayout { Spacing = 8 };
            var selectAvatarButton = Theme.GhostButton(Loc.Tr("avatar_choose"));
            selectAvatarButton.Clicked += async (_, _) => await SelectAvatarAsync(avatarPreview);
            var removeAvatarButton = Theme.GhostButton(Loc.Tr("avatar_remove"));
            removeAvatarButton.Clicked += async (_, _) =>
            {
                AudioService.PlayClick();
                try
                {
                    UserAvatarService.ClearAvatar();
                    RefreshAvatarPreview(avatarPreview);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await this.DisplayAlert(Loc.Tr("error"), ex.Message, Loc.Tr("ok"));
                }
            };
            avatarButtons.Children.Add(selectAvatarButton);
            avatarButtons.Children.Add(removeAvatarButton);

            var profileBody = new VerticalStackLayout { Spacing = 10 };
            profileBody.Children.Add(Theme.SectionTitle(Loc.Tr("section_profile")));
            profileBody.Children.Add(avatarFrame);
            profileBody.Children.Add(Theme.Muted(Loc.Tr("avatar_hint"), 12));
            profileBody.Children.Add(avatarButtons);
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

            // ---- Chat history ----
            var clearChatButton = Theme.GhostButton(Loc.Tr("clear_chat"));
            clearChatButton.HorizontalOptions = LayoutOptions.Start;
            clearChatButton.Clicked += async (_, _) =>
            {
                AudioService.PlayClick();
                bool confirmed = await this.DisplayAlert(
                    Loc.Tr("clear_chat_title"),
                    Loc.Tr("clear_chat_text"),
                    Loc.Tr("clear"), Loc.Tr("cancel"));
                if (!confirmed) return;

                VizyaLlmService.ClearDialogueHistory();
                await this.DisplayAlert(Loc.Tr("done"), Loc.Tr("chat_cleared"), Loc.Tr("ok"));
            };

            var chatBody = new VerticalStackLayout { Spacing = 10 };
            chatBody.Children.Add(Theme.SectionTitle(Loc.Tr("section_chat")));
            chatBody.Children.Add(Theme.Muted(Loc.Tr("chat_hint"), 12));
            chatBody.Children.Add(clearChatButton);

            // ---- Content mods ----
            var importModButton = Theme.PrimaryButton(Loc.Tr("mod_add"));
            importModButton.HorizontalOptions = LayoutOptions.Start;
            importModButton.Clicked += async (_, _) => await ImportModAsync();

            _modsList = new VerticalStackLayout { Spacing = 8 };
            var modsBody = new VerticalStackLayout { Spacing = 10 };
            modsBody.Children.Add(Theme.SectionTitle(Loc.Tr("mods_section")));
            modsBody.Children.Add(Theme.Muted(Loc.Tr("mods_hint"), 12));
            modsBody.Children.Add(importModButton);
            modsBody.Children.Add(_modsList);
            RefreshModsList();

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

            // ---- Support ----
            var donateBtn = Theme.PrimaryButton(Loc.Tr("donate_button"));
            donateBtn.HorizontalOptions = LayoutOptions.Start;
            donateBtn.Clicked += async (_, _) =>
            {
                AudioService.PlayClick();
                try
                {
                    // Opens the author's donation page in the system browser.
                    await Browser.Default.OpenAsync(DonateUrl, BrowserLaunchMode.SystemPreferred);
                }
                catch
                {
                    // No browser on this device: at least hand the link over.
                    await Clipboard.Default.SetTextAsync(DonateUrl);
                    await this.DisplayAlert(Loc.Tr("error"), Loc.Tr("donate_fallback"), Loc.Tr("ok"));
                }
            };

            var supportBody = new VerticalStackLayout { Spacing = 10 };
            supportBody.Children.Add(Theme.SectionTitle(Loc.Tr("section_support")));
            supportBody.Children.Add(Theme.Muted(Loc.Tr("donate_hint"), 13));
            supportBody.Children.Add(donateBtn);

            var version = Theme.Faint("Moodly 1.0", 12);
            version.HorizontalTextAlignment = TextAlignment.Center;
            version.Margin = new Thickness(0, 6, 0, 0);

            _titleLabel = new Label
            {
                Text = Loc.Tr("settings_title"),
                FontSize = 24,
                FontAttributes = FontAttributes.Bold,
                Margin = new Thickness(0, 0, 0, 2)
            };
            _profileCard = Theme.Card(profileBody);
            _appearanceCard = Theme.Card(appearanceBody);
            _languageCard = Theme.Card(languageBody);
            _chatCard = Theme.Card(chatBody);
            _modsCard = Theme.Card(modsBody);
            _supportCard = Theme.Card(supportBody);
            _dataCard = Theme.Card(dataBody);

            var contentGrid = new Grid
            {
                Padding = new Thickness(20, 16, 20, 126),
                ColumnSpacing = 14,
                RowSpacing = 14,
                HorizontalOptions = LayoutOptions.Center,
                MaximumWidthRequest = 1100
            };
            void ArrangeSettings(double width)
            {
                bool wide = width >= 760;
                if (contentGrid.ColumnDefinitions.Count == (wide ? 2 : 1)) return;

                contentGrid.Children.Clear();
                contentGrid.RowDefinitions.Clear();
                contentGrid.ColumnDefinitions.Clear();
                contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                if (wide)
                    contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

                void AddRow(View first, View? second = null)
                {
                    int row = contentGrid.RowDefinitions.Count;
                    contentGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    contentGrid.Add(first, 0, row);
                    if (second != null)
                        contentGrid.Add(second, 1, row);
                }

                AddRow(_titleLabel);
                Grid.SetColumnSpan(_titleLabel, wide ? 2 : 1);
                if (wide)
                {
                    AddRow(_profileCard, _appearanceCard);
                    AddRow(_languageCard, _chatCard);
                    AddRow(_modsCard, _supportCard);
                }
                else
                {
                    AddRow(_profileCard);
                    AddRow(_appearanceCard);
                    AddRow(_languageCard);
                    AddRow(_chatCard);
                    AddRow(_modsCard);
                    AddRow(_supportCard);
                }
                AddRow(_dataCard);
                Grid.SetColumnSpan(_dataCard, wide ? 2 : 1);
                AddRow(version);
                Grid.SetColumnSpan(version, wide ? 2 : 1);
            }
            contentGrid.SizeChanged += (_, _) => ArrangeSettings(contentGrid.Width);
            ArrangeSettings(0);

            var scroll = new ScrollView { Content = contentGrid };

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

            RefreshModsList();
            if (_entrancePlayed) return;
            _entrancePlayed = true;
            Motion.EnterCascade(new VisualElement[] { _titleLabel, _profileCard, _appearanceCard, _languageCard, _chatCard, _modsCard, _supportCard, _dataCard });
        }

        private async Task SelectAvatarAsync(Image preview)
        {
            AudioService.PlayClick();
            try
            {
                FileResult? image = await FilePicker.Default.PickAsync(new PickOptions
                {
                    PickerTitle = Loc.Tr("avatar_pick_title"),
                    FileTypes = FilePickerFileType.Images
                });
                if (image == null) return;

                await UserAvatarService.SetAvatarAsync(image);
                RefreshAvatarPreview(preview);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                await this.DisplayAlert(Loc.Tr("error"),
                    Loc.Tr("avatar_invalid").Replace("{0}", ex.Message), Loc.Tr("ok"));
            }
        }

        private static void RefreshAvatarPreview(Image preview)
        {
            preview.Source = UserAvatarService.CreateImageSource();
        }

        private async Task ImportModAsync()
        {
            AudioService.PlayClick();
            try
            {
                var packageType = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    { DevicePlatform.WinUI, new[] { ".moodlymod" } },
                    { DevicePlatform.Android, new[] { "application/zip", "application/octet-stream" } },
                    { DevicePlatform.iOS, new[] { "public.zip-archive", "public.data" } },
                    { DevicePlatform.MacCatalyst, new[] { "public.zip-archive", "public.data" } }
                });

                FileResult? file = await FilePicker.Default.PickAsync(new PickOptions
                {
                    PickerTitle = Loc.Tr("mod_picker_title"),
                    FileTypes = packageType
                });
                if (file == null) return;

                InstalledMod installed = await ModPackageService.InstallAsync(file);
                RefreshModsList();
                await this.DisplayAlert(Loc.Tr("done"),
                    Loc.Tr("mod_installed").Replace("{0}", installed.Name), Loc.Tr("ok"));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
            {
                await this.DisplayAlert(Loc.Tr("error"),
                    Loc.Tr("mod_install_failed").Replace("{0}", ex.Message), Loc.Tr("ok"));
            }
        }

        private void RefreshModsList()
        {
            _modsList.Children.Clear();
            foreach (InstalledMod mod in ModPackageService.GetInstalledMods())
            {
                var description = new VerticalStackLayout { Spacing = 2 };
                description.Children.Add(new Label { Text = $"{mod.Name}  v{mod.Version}", FontSize = 14 });
                var featureNames = new List<string>();
                foreach (string feature in mod.Features)
                    featureNames.Add(Loc.Tr($"mod_feature_{feature}"));
                description.Children.Add(Theme.Muted(string.Join(", ", featureNames), 11));

                var removeButton = Theme.GhostButton(Loc.Tr("mod_remove"));
                removeButton.Clicked += async (_, _) =>
                {
                    bool confirmed = await this.DisplayAlert(
                        Loc.Tr("mod_remove_title"),
                        Loc.Tr("mod_remove_text").Replace("{0}", mod.Name),
                        Loc.Tr("delete"), Loc.Tr("cancel"));
                    if (!confirmed) return;

                    ModPackageService.Remove(mod.Id);
                    RefreshModsList();
                };

                var row = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } }, ColumnSpacing = 8 };
                row.Add(description, 0, 0);
                row.Add(removeButton, 1, 0);
                _modsList.Children.Add(row);
            }

            if (_modsList.Children.Count == 0)
                _modsList.Children.Add(Theme.Faint(Loc.Tr("mods_empty"), 12));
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