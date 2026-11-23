using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Moodly_2V.Services;
using Moodly_2V.Services.Localization;

namespace Moodly_2V.Pages
{
    public class BotPage : ContentPage
    {
        private readonly ScrollView _scroll;
        private readonly VerticalStackLayout _messagesPanel;
        private readonly Entry _userInput;
        private readonly Grid _header;
        private readonly Grid _inputRow;

        // Entrance plays once per page lifetime; bubbles only animate after it.
        private bool _entrancePlayed;

        public BotPage()
        {
            Title = Loc.Tr("bot_title");
            Theme.ApplyPage(this);

            var avatar = new Border
            {
                WidthRequest = 36,
                HeightRequest = 36,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 18 }
            };
            Theme.BindColor(avatar, Border.BackgroundColorProperty, Theme.Accent, Theme.Accent);
            avatar.Content = new Image { Source = "vizya_normal.png", Aspect = Aspect.AspectFill };

            var nameColumn = new VerticalStackLayout { Spacing = 1 };
            nameColumn.Children.Add(new Label { Text = Loc.Tr("bot_name"), FontSize = 18, FontAttributes = FontAttributes.Bold });
            nameColumn.Children.Add(Theme.Muted(Loc.Tr("bot_online"), 12));

            _header = new Grid();
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            _header.ColumnSpacing = 12;
            _header.Add(avatar, 0, 0);
            _header.Add(nameColumn, 1, 0);

            _messagesPanel = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(0, 2, 0, 10) };
            _scroll = new ScrollView { Content = _messagesPanel };

            _userInput = new Entry { Placeholder = Loc.Tr("bot_input_placeholder"), MaxLength = 500 };
            _userInput.Completed += (_, _) => Send();

            var sendBtn = Theme.PrimaryButton(Loc.Tr("bot_send"));
            sendBtn.Clicked += (_, _) => Send();

            _inputRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            _inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            _inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _inputRow.ColumnSpacing = 8;
            _inputRow.Add(Theme.Field(_userInput), 0, 0);
            _inputRow.Add(sendBtn, 1, 0);

            var body = new VerticalStackLayout { Spacing = 0 };
            body.Children.Add(_header);
            body.Children.Add(_scroll);

            var root = new Grid { Padding = new Thickness(20, 16, 20, 10) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Add(body, 0, 0);
            root.Add(_inputRow, 0, 1);
            root.Add(new Controls.FloatingNavBar(), 0, 2);

            // The backdrop covers the whole grid, not just the first row.
            var backdrop = Theme.Backdrop();
            Grid.SetRowSpan(backdrop, 3);
            root.Children.Insert(0, backdrop);

            Content = root;

            Motion.AttachPressFeedbackInTree(this);

            AddBotMessage(Loc.Tr("bot_greeting"), animate: false);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            if (_entrancePlayed) return;
            _entrancePlayed = true;
            // Header, chat and the input bar arrive one after another.
            Motion.EnterCascade(new VisualElement[] { _header, _scroll, _inputRow });
        }

        private void AddBotMessage(string text, bool animate = true)
        {
            var bubble = BuildBubble(text, fromUser: false);
            _messagesPanel.Children.Add(bubble);
            if (animate && _entrancePlayed) Motion.BubbleIn(bubble, fromRight: false);
            ScrollToEnd();
        }

        private void AddUserMessage(string text)
        {
            var bubble = BuildBubble(text, fromUser: true);
            _messagesPanel.Children.Add(bubble);
            if (_entrancePlayed) Motion.BubbleIn(bubble, fromRight: true);
            ScrollToEnd();
        }

        private Border BuildBubble(string text, bool fromUser)
        {
            var label = new Label
            {
                Text = text,
                FontSize = 14,
                LineBreakMode = LineBreakMode.WordWrap
            };

            var bubble = new Border
            {
                Padding = new Thickness(13, 10),
                Margin = fromUser ? new Thickness(48, 0, 0, 0) : new Thickness(0, 0, 48, 0),
                StrokeThickness = fromUser ? 0 : 1,
                StrokeShape = new RoundRectangle { CornerRadius = 18 },
                HorizontalOptions = fromUser ? LayoutOptions.End : LayoutOptions.Start,
                MaximumWidthRequest = 420,
                Content = label
            };

            if (fromUser)
            {
                label.TextColor = Colors.White;
                Theme.BindColor(bubble, Border.BackgroundColorProperty, Theme.Accent, Theme.Accent);
            }
            else
            {
                Theme.BindColor(label, Label.TextColorProperty, Theme.TextLight, Theme.TextDark);
                Theme.BindColor(bubble, Border.BackgroundColorProperty, Theme.ChipLight, Theme.CardDark);
                Theme.BindColor(bubble, Border.StrokeProperty, Theme.LineLight, Theme.LineDark);
            }

            return bubble;
        }

        private async void ScrollToEnd()
        {
            await Task.Delay(60);
            await _scroll.ScrollToAsync(_messagesPanel, ScrollToPosition.End, true);
        }

        private async void Send()
        {
            var text = _userInput.Text?.Trim();
            if (string.IsNullOrEmpty(text)) return;

            AudioService.PlayClick();
            AddUserMessage(text);
            _userInput.Text = string.Empty;

            await Task.Delay(400);
            AddBotMessage(Reply(text.ToLowerInvariant()));
        }

        // Keywords of every supported topic live in all three languages, so the bot
        // understands the user no matter which language they write in; the answer
        // is always rendered in the current UI language via the Loc catalog.
        private static readonly (string[] Keys, string ReplyKey)[] Topics =
        {
            (new[] { "устал", "тяжело", "нет сил", "вымот",
                     "стомл", "цяжка", "няма сіл", "змотаны",
                     "tired", "exhaust", "no energy", "drained" }, "bot_reply_tired"),
            (new[] { "тревог", "стресс", "паник", "боюсь", "волну",
                     "трыво", "стрэс", "панік", "баюся", "хвалю",
                     "anxiet", "stress", "panic", "scared", "worried" }, "bot_reply_anxious"),
            (new[] { "грустно", "плохо", "обид", "тоск", "плак",
                     "сумна", "дрэнна", "крыўд", "туга", "плач",
                     "sad", "unhappy", "upset", "cry", "awful" }, "bot_reply_sad"),
            (new[] { "хорош", "рад", "супер", "отлично", "приятн", "люблю",
                     "добра", "радас", "супер", "выдатна", "прыемн", "каха",
                     "good", "great", "glad", "love", "nice", "wonderful", "happy" }, "bot_reply_happy"),
            (new[] { "не спал", "бессон", "перегруз",
                     "не спаў", "бессан", "перагруз",
                     "didn't sleep", "insomnia", "overload", "no sleep" }, "bot_reply_overload"),
            (new[] { "привет", "здравств", "как дела",
                     "прывітанне", "вітанне", "як справы",
                     "hello", "hi", "hey", "how are you" }, "bot_reply_hello")
        };

        private static string Reply(string text)
        {
            foreach (var (keys, replyKey) in Topics)
                foreach (var key in keys)
                    if (text.Contains(key))
                        return Loc.Tr(replyKey);

            return Loc.Tr("bot_reply_default");
        }
    }
}