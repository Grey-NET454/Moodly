using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Moodly_2V.Models;
using Moodly_2V.Services;
using Moodly_2V.Services.Localization;

namespace Moodly_2V.Pages
{
    public class EntriesPage : ContentPage
    {
        private readonly CollectionView _notesList;
        private readonly Label _countLabel;
        private readonly VerticalStackLayout _emptyState;
        private readonly Border _avatar;
        private readonly Grid _header;
        private readonly Grid _listArea;

        private bool _entrancePlayed;

        public EntriesPage()
        {
            Title = Loc.Tr("entries_title");
            Theme.ApplyPage(this);

            _countLabel = Theme.Muted("", 13);
            _avatar = Theme.LetterAvatar("?", Theme.Accent, 36);

            _header = new Grid { Padding = new Thickness(0, 0, 0, 12) };
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _header.ColumnSpacing = 8;
            var headerText = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center };
            headerText.Children.Add(new Label { Text = Loc.Tr("entries_title"), FontSize = 24, FontAttributes = FontAttributes.Bold });
            headerText.Children.Add(_countLabel);
            _header.Add(headerText, 0, 0);

            // Opens the mood statistics page (calendar + charts).
            var statsBtn = Theme.GhostButton("📊");
            statsBtn.VerticalOptions = LayoutOptions.Center;
            statsBtn.Clicked += async (_, _) =>
            {
                AudioService.PlayClick();
                await Shell.Current.GoToAsync("stats");
            };
            _header.Add(statsBtn, 1, 0);

            _header.Add(_avatar, 2, 0);

            _notesList = new CollectionView
            {
                BackgroundColor = Colors.Transparent,
                SelectionMode = SelectionMode.None,
                HorizontalOptions = LayoutOptions.Center,
                MaximumWidthRequest = 1000,
                // Bottom margin keeps the last card clear of the floating dock.
                Margin = new Thickness(0, 0, 0, 112),
                ItemTemplate = new DataTemplate(BuildCard)
            };

            _emptyState = new VerticalStackLayout
            {
                Spacing = 6,
                Padding = new Thickness(0, 60, 0, 0),
                HorizontalOptions = LayoutOptions.Center
            };
            _emptyState.Children.Add(new Label
            {
                Text = Loc.Tr("entries_empty_title"),
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center
            });
            _emptyState.Children.Add(Theme.Muted(Loc.Tr("entries_empty_hint"), 13));

            _listArea = new Grid();
            _listArea.Children.Add(_notesList);
            _listArea.Children.Add(_emptyState);

            var root = new Grid { Padding = new Thickness(20, 16, 20, 0) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
            root.Add(_header, 0, 0);
            root.Add(_listArea, 0, 1);

            // The dock floats over the list; the area around it stays transparent.
            var shell = new Grid
            {
                Children =
                {
                    Theme.Backdrop(),
                    root,
                    new Controls.FloatingNavBar()
                }
            };

            Content = shell;

            Motion.AttachPressFeedbackInTree(this);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            Reload();

            if (_entrancePlayed) return;
            _entrancePlayed = true;
            Motion.EnterCascade(new VisualElement[] { _header, _listArea });
        }

        private async void Reload()
        {
            var notes = await StorageService.LoadNotesAsync();
            var ordered = notes.OrderByDescending(n => n.Timestamp).ToList();

            _notesList.ItemsSource = ordered;
            _emptyState.IsVisible = ordered.Count == 0;
            _countLabel.Text = ordered.Count == 0
                ? Loc.Tr("entries_empty_word")
                : $"{ordered.Count} {Loc.EntriesWord(ordered.Count)}";

            ImageSource? avatarSource = UserAvatarService.CreateImageSource();
            if (avatarSource != null)
            {
                _avatar.Content = new Image { Source = avatarSource, Aspect = Aspect.AspectFill };
            }
            else
            {
                var name = UserService.GetName();
                _avatar.Content = new Label
                {
                    Text = string.IsNullOrWhiteSpace(name) ? Loc.Tr("self_initial") : name.Substring(0, 1).ToUpperInvariant(),
                    TextColor = Colors.White,
                    FontSize = 15,
                    FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                };
            }
        }

        // ---- item template ----
        private Border BuildCard()
        {
            var mood = new Label { FontSize = 22, VerticalOptions = LayoutOptions.Start };
            mood.SetBinding(Label.TextProperty, "Mood");

            var date = Theme.Faint("", 12);
            date.SetBinding(Label.TextProperty, "DateDisplay");

            var text = new Label
            {
                FontSize = 14,
                LineBreakMode = LineBreakMode.WordWrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            text.SetBinding(Label.TextProperty, "Text");
            Theme.BindColor(text, Label.TextColorProperty, Color.FromArgb("#3F4658"), Color.FromArgb("#C7D0E0"));

            var photo = new Image
            {
                Aspect = Aspect.AspectFill
            };
            var photoBinding = new Binding("PhotoPath");
            photoBinding.Converter = new PhotoSourceConverter();
            photo.SetBinding(Image.SourceProperty, photoBinding);

            var photoFrame = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                HeightRequest = 120,
                Margin = new Thickness(0, 10, 0, 0),
                IsVisible = false,
                Content = photo
            };
            photoFrame.SetBinding(VisualElement.IsVisibleProperty, "HasPhoto");

            var body = new VerticalStackLayout { Spacing = 2 };
            body.Children.Add(date);
            body.Children.Add(text);

            var deleteBtn = new Button
            {
                Text = Loc.Tr("delete"),
                FontSize = 12,
                Padding = new Thickness(10, 6),
                CornerRadius = 12,
                MinimumHeightRequest = 32,
                VerticalOptions = LayoutOptions.Center
            };
            Theme.BindColor(deleteBtn, Button.TextColorProperty, Theme.MutedLight, Theme.MutedDark);
            Theme.BindColor(deleteBtn, VisualElement.BackgroundColorProperty, Theme.ChipLight, Theme.ChipDark);
            deleteBtn.Clicked += OnDeleteClicked;

            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Add(mood, 0, 0);
            row.Add(body, 1, 0);
            row.Add(deleteBtn, 2, 0);

            var content = new VerticalStackLayout { Spacing = 0 };
            content.Children.Add(row);
            content.Children.Add(photoFrame);

            var card = Theme.Card(content, radius: 18, padding: 14);
            card.Margin = new Thickness(0, 0, 0, 10);
            Motion.AttachPressFeedback(deleteBtn);
            return card;
        }

        private async void OnDeleteClicked(object sender, EventArgs e)
        {
            if (sender is not Button button) return;
            if (button.BindingContext is not Note note) return;

            AudioService.PlayClick();
            bool confirmed = await this.DisplayAlert(
                Loc.Tr("delete_entry_title"),
                string.IsNullOrEmpty(note.Text) ? note.Mood : note.Text,
                Loc.Tr("delete"), Loc.Tr("cancel"));
            if (!confirmed) return;

            await StorageService.DeleteNoteAsync(note.Id);
            Reload();
        }

        private class PhotoSourceConverter : IValueConverter
        {
            public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            {
                var path = value as string;
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    return null;
                return ImageSource.FromStream(() => File.OpenRead(path));
            }

            public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }
    }
}