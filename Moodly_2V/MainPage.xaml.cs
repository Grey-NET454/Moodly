using System;
using System.IO;
using System.Linq;
using Microsoft.Maui.Controls;
using Moodly_2V.Controls;
using Moodly_2V.Models;
using Moodly_2V.Services;
using Moodly_2V.Services.Localization;

namespace Moodly_2V
{
    public partial class MainPage : ContentPage
    {
        private string _selectedMood = "";
        private string _photoPath = "";

        // The greeting is shown once per app session, not on every visit to the page.
        static bool _welcomePlayed;

        public MainPage()
        {
            InitializeComponent();
            Theme.ApplyPage(this);
            RootGrid.Children.Insert(0, Theme.Backdrop());
            Motion.AttachPressFeedbackInTree(this);

            // Mood buttons carry their own tint, so it has to be applied from code.
            foreach (var button in MoodRow.Children.OfType<Button>())
                MoodButtons.Prepare(button);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            UpdateGreeting();
            MoodButtons.RefreshTints(MoodRow, _selectedMood);
            _ = RefreshLastEntryAsync();
            _ = PlayIntroAsync();
        }

        // Blocks that make up the page; they arrive one after another.
        private VisualElement[] EntranceBlocks => new VisualElement[] { HeaderRow, MoodCard, LastEntryCard };

        private async System.Threading.Tasks.Task PlayIntroAsync()
        {
            if (!_welcomePlayed)
            {
                _welcomePlayed = true;

                // Hold the page back until the greeting has dissolved into it.
                foreach (var block in EntranceBlocks)
                    if (block != null) block.Opacity = 0;

                await WelcomeLayer.PlayAsync();
            }

            Motion.EnterCascade(EntranceBlocks);
        }

        // Greeting follows the time of day; avatar shows the saved profile initial.
        private void UpdateGreeting()
        {
            int hour = DateTime.Now.Hour;
            GreetingLabel.Text = hour switch
            {
                < 6 => Loc.Tr("greet_night"),
                < 12 => Loc.Tr("greet_morning"),
                < 18 => Loc.Tr("greet_day"),
                _ => Loc.Tr("greet_evening")
            };
            // Date follows the active localization culture set by Loc.
            DateLabel.Text = System.Globalization.CultureInfo.CurrentCulture.TextInfo
                .ToTitleCase(DateTime.Now.ToString("dddd, d MMMM", System.Globalization.CultureInfo.CurrentCulture));

            var name = UserService.GetName();
            AvatarLetter.Text = string.IsNullOrWhiteSpace(name) ? "M" : name.Substring(0, 1).ToUpperInvariant();

            ImageSource? avatar = UserAvatarService.CreateImageSource();
            AvatarBorder.Content = avatar == null
                ? AvatarLetter
                : new Image { Source = avatar, Aspect = Aspect.AspectFill };
        }

        private void MoodButton_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            if (sender is not Button selected) return;

            _selectedMood = selected.Text;

            foreach (var button in MoodRow.Children.OfType<Button>())
            {
                var isSelected = button == selected;
                MoodButtons.SetSelected(button, isSelected);
            }
        }

        private async void AddPhoto_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            try
            {
                var result = await FilePicker.Default.PickAsync(new PickOptions
                {
                    PickerTitle = Loc.Tr("choose_photo"),
                    FileTypes = FilePickerFileType.Images
                });

                if (result == null) return;

                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Moodly", "Photos");
                if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);

                var dest = Path.Combine(folder, result.FileName);
                using (var source = await result.OpenReadAsync())
                using (var targetStream = File.Create(dest))
                {
                    await source.CopyToAsync(targetStream);
                }

                _photoPath = dest;
                var captured = dest;
                PhotoPreview.Source = ImageSource.FromStream(() => File.OpenRead(captured));
                PhotoPreviewGrid.IsVisible = true;
                PhotoLabel.Text = Loc.Tr("replace_photo");
            }
            catch
            {
                await this.DisplayAlert(Loc.Tr("error"), Loc.Tr("photo_pick_failed"), Loc.Tr("ok"));
            }
        }

        private void RemovePhoto_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            _photoPath = "";
            PhotoPreview.Source = null;
            PhotoPreviewGrid.IsVisible = false;
            PhotoLabel.Text = Loc.Tr("add_photo");
        }

        private async void SaveEntry_Clicked(object sender, EventArgs e)
        {
            AudioService.PlayClick();
            if (string.IsNullOrEmpty(_selectedMood))
            {
                await this.DisplayAlert(Loc.Tr("mood_needed_title"), Loc.Tr("mood_needed_text"), Loc.Tr("got_it"));
                return;
            }

            await StorageService.AddNoteAsync(new Note
            {
                Mood = _selectedMood,
                Text = NoteEditor.Text ?? "",
                PhotoPath = _photoPath,
                Timestamp = DateTime.UtcNow
            });

            ResetForm();
            await RefreshLastEntryAsync();

            // A short acknowledgement that the entry really landed.
            await Motion.PulseAsync(LastEntryCard, peak: 1.025, ms: 260);
        }

        private void ResetForm()
        {
            _selectedMood = "";
            _photoPath = "";
            NoteEditor.Text = string.Empty;
            PhotoPreview.Source = null;
            PhotoPreviewGrid.IsVisible = false;
            PhotoLabel.Text = Loc.Tr("add_photo");

            MoodButtons.ClearAll(MoodRow);
        }

        private async System.Threading.Tasks.Task RefreshLastEntryAsync()
        {
            var note = await StorageService.GetLatestAsync();
            if (note == null)
            {
                LastEntryCard.IsVisible = false;
                return;
            }

            LastEntryCard.IsVisible = true;
            LastMoodLabel.Text = string.IsNullOrEmpty(note.Mood) ? "🙂" : note.Mood;
            LastTextLabel.Text = string.IsNullOrEmpty(note.Text) ? Loc.Tr("entry_no_text") : note.Text;
            LastDateLabel.Text = note.DateDisplay;
        }
    }
}