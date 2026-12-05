using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Moodly_2V.Services;
using Moodly_2V.Services.DataBase;
using Moodly_2V.Services.Localization;
using Moodly_2V.Services.Mods;
using Moodly_2V.Services.Vizya;

namespace Moodly_2V.Pages
{
    /// <summary>
    /// Страница Визи: чат с компаньоном. Без рамок и лишних надписей -
    /// только персонаж, сообщения и ввод. Персонаж входит с анимацией
    /// (спиной -> полуповорот -> лицом), левитирует и дёргается при смене
    /// спрайта; ответы печатаются посимвольно.
    /// </summary>
    public class BotPage : ContentPage
    {
        // Спрайт-состояния персонажа (файлы лежат в Resources/Visya_Sprites).
        private const string SpriteBack = "vizya_back.png";
        private const string SpriteTurn = "vizya_turn.png";
        private const string SpriteNormal = "vizya_normal.png";

        // Вход персонажа играется один раз за сессию приложения.
        static bool _entranceShown;

        // Сколько сохранённых реплик показывать при входе и сколько пузырей
        // держать в панели.
        private const int HistoryLimit = 20;
        private const int MaxBubbles = 60;

        private readonly ScrollView _scroll;
        private readonly VerticalStackLayout _messagesPanel;
        private readonly Border _chatFrame;
        private readonly Button _gameStopButton;
        private View? _gameOptionsPanel;
        private ModQuiz? _activeModGame;
        private readonly Entry _userInput;
        private readonly Button _sendBtn;
        private readonly Image _sprite;
        private readonly Grid _spriteHolder;

        private string _spriteSource = SpriteBack;
        private bool _greetingSent;
        private bool _typing;
        private bool _entrancePlayed;

        // Идентификатор беседы: один и тот же между входами на страницу и
        // перезапусками приложения, иначе сохранённый диалог не находился.
        private string _sessionId = MoodlyDataBase.GetVizyaSessionId();
        private CancellationTokenSource? _genCts;

        // Теги настроения от LLM -> спрайт персонажа.
        private static readonly Dictionary<string, string> MoodSprites = new()
        {
            ["calm"] = SpriteNormal,
            ["joy"] = "vizya_happy.png",
            ["care"] = "vizya_caring.png",
            ["play"] = "vizya_playful.png",
            ["think"] = "vizya_thinks.png",
            ["tired"] = "vizya_tired.png",
            ["scared"] = "vizya_scared.png",
            ["how"] = "vizya_how.png",
            ["intervene"] = "vizya_intervention.png",
            ["negligent"] = "vizya_negligent.png",
            ["creepy"] = "vizya_creepysmile.png"
        };

        private bool _modelHintShown;

        public BotPage()
        {
            Title = Loc.Tr("bot_title");
            Theme.ApplyPage(this);

            // ---- Character: outer holder floats, inner image twitches ----
            _sprite = new Image
            {
                Source = ResolveSpriteSource(_spriteSource),
                WidthRequest = 240,
                HeightRequest = 240,
                Aspect = Aspect.AspectFit,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.End
            };

            _spriteHolder = new Grid
            {
                HeightRequest = 250,
                Margin = new Thickness(0, 8, 0, 0),
                Children = { _sprite }
            };

            // ---- Chat ----
            _messagesPanel = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(0, 6, 0, 8) };
            _scroll = new ScrollView
            {
                Content = _messagesPanel,
                BackgroundColor = Colors.Transparent,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill
            };

            _gameStopButton = Theme.GhostButton(Loc.Tr("game_quit"));
            _gameStopButton.IsVisible = false;
            _gameStopButton.HorizontalOptions = LayoutOptions.Fill;
            _gameStopButton.Clicked += async (_, _) => await StopGameAsync();

            var chatContent = new Grid();
            chatContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
            chatContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            chatContent.Add(_scroll, 0, 0);
            chatContent.Add(_gameStopButton, 0, 1);

            _chatFrame = new Border
            {
                Content = chatContent,
                Padding = new Thickness(10),
                Margin = new Thickness(0, 4),
                Stroke = Color.FromArgb("#BFC5CE"),
                StrokeThickness = 3,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
                {
                    CornerRadius = new Microsoft.Maui.CornerRadius(22)
                },
                BackgroundColor = Color.FromArgb("#18FFFFFF"),
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill
            };

            // ---- Input ----
            _userInput = new Entry
            {
                Placeholder = Loc.Tr("bot_input_placeholder"),
                MaxLength = 500,
                BackgroundColor = Colors.Transparent
            };
            _userInput.Completed += (_, _) => Send();

            _sendBtn = Theme.PrimaryButton(Loc.Tr("bot_send"));
            _sendBtn.Clicked += (_, _) => Send();

            var inputRow = new Grid { Margin = new Thickness(0, 6, 0, 0), ColumnSpacing = 8 };
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            inputRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputRow.Add(Theme.Field(_userInput), 0, 0);
            inputRow.Add(_sendBtn, 1, 0);

            // ---- Layout: character on top, chat fills the middle, input at bottom ----
            // Внутренний grid держит отступы, внешний - фон.
            var content = new Grid
            {
                Padding = new Thickness(16, 8, 16, 10),
                MaximumWidthRequest = 900,
                HorizontalOptions = LayoutOptions.Center
            };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.Add(_spriteHolder, 0, 0);
            content.Add(_chatFrame, 0, 1);
            content.Add(inputRow, 0, 2);
            content.Add(new Controls.FloatingNavBar(), 0, 3);
            content.SizeChanged += (_, _) =>
            {
                double spriteSize = Math.Clamp(content.Height * 0.28, 120, 240);
                _sprite.WidthRequest = spriteSize;
                _sprite.HeightRequest = spriteSize;
                _spriteHolder.HeightRequest = spriteSize + 10;
            };

            Padding = 0;
            var root = new Grid { Padding = 0, Margin = 0 };
            root.Children.Add(Theme.Backdrop());
            root.Children.Add(content);

            Content = root;

            Motion.AttachPressFeedbackInTree(this);
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();

            string currentSessionId = MoodlyDataBase.GetVizyaSessionId();
            if (_sessionId != currentSessionId)
            {
                _sessionId = currentSessionId;
                _messagesPanel.Children.Clear();
                _greetingSent = false;
            }

            if (!_entrancePlayed)
            {
                _entrancePlayed = true;
                Motion.EnterCascade(new VisualElement[] { _spriteHolder, _scroll });
            }

            Motion.StartFloat(_spriteHolder, bobPx: 7, tiltDeg: 0.2, periodMs: 3600);

            if (_greetingSent) return;
            _greetingSent = true;

            if (!_entranceShown)
            {
                _entranceShown = true;
                await PlayEntranceAsync();
            }
            else
            {
                await ShowSpriteAsync(SpriteNormal);
            }

            // Возвращаем сохранённую беседу: пузыри появляются сразу, без
            // посимвольной печати. Идентификатор диалога теперь постоянный,
            // поэтому история доживает до следующего запуска приложения.
            if (RestoreSavedDialogue() > 0)
            {
                ScrollToEnd();
                return;
            }

            string greeting = Loc.Tr("bot_greeting");
            await TypeBotMessageAsync(greeting);
            SaveVisya(greeting, "joy");
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            // Отменяем генерацию, если пользователь ушёл со страницы.
            _genCts?.Cancel();
            _genCts?.Dispose();
            _genCts = null;
            Motion.StopFloat(_spriteHolder);
            VizyaLlmService.CancelGeneration();
            VizyaGamesService.Stop();
            _activeModGame = null;
            _gameStopButton.IsVisible = false;
            RemoveGameOptions();
        }

        // ---------------- Персонаж ----------------

        // Первый вход: спиной -> полуповорот -> лицом, с дёрганьем на каждом шаге.
        private async Task PlayEntranceAsync()
        {
            if (!Motion.Enabled)
            {
                _sprite.Source = SpriteNormal;
                _spriteSource = SpriteNormal;
                return;
            }

            await Task.Delay(700);
            await ShowSpriteAsync(SpriteTurn);
            await Task.Delay(650);
            await ShowSpriteAsync(SpriteNormal);
            await Task.Delay(450);
        }

        private static string ResolveSpriteSource(string source)
        {
            string mood = source switch
            {
                "vizya_normal.png" => "calm",
                "vizya_happy.png" => "joy",
                "vizya_caring.png" => "care",
                "vizya_playful.png" => "play",
                "vizya_thinks.png" => "think",
                "vizya_tired.png" => "tired",
                "vizya_scared.png" => "scared",
                "vizya_how.png" => "how",
                "vizya_intervention.png" => "intervene",
                "vizya_negligent.png" => "negligent",
                "vizya_creepysmile.png" => "creepy",
                _ => string.Empty
            };

            return ModPackageService.ResolveSprite(mood, source) ?? source;
        }

        // Меняет спрайт и мягко покачивает изображение; левитация идёт отдельно
        // на контейнере и потому не сбивается сменой эмоции.
        private async Task ShowSpriteAsync(string source)
        {
            bool changed = _spriteSource != source;
            _spriteSource = source;
            _sprite.Source = ResolveSpriteSource(source);

            if (!changed || !Motion.Enabled) return;

            _sprite.Rotation = 0;
            await _sprite.RotateToAsync(2.2, 90, Easing.SinInOut);
            await _sprite.RotateToAsync(-2.2, 90, Easing.SinInOut);
            await _sprite.RotateToAsync(1.8, 85, Easing.SinInOut);
            await _sprite.RotateToAsync(-1.8, 85, Easing.SinInOut);
            await _sprite.RotateToAsync(0, 120, Easing.CubicOut);
        }

        // ---------------- Сообщения ----------------

        // Создаёт пузырь Визи и аватар рядом с ним; Label нужен для потокового текста.
        private static (Grid Row, Label Label) CreateBotBubble(string initialText = "")
        {
            var label = new Label
            {
                Text = initialText,
                FontSize = 14,
                LineBreakMode = LineBreakMode.WordWrap
            };

            var bubble = new Border
            {
                Padding = new Thickness(13, 10),
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
                {
                    CornerRadius = new Microsoft.Maui.CornerRadius(20)
                },
                HorizontalOptions = LayoutOptions.Start,
                MaximumWidthRequest = 420,
                Content = label
            };
            Theme.BindColor(label, Label.TextColorProperty, Theme.TextLight, Theme.TextDark);
            Theme.BindColor(bubble, Border.BackgroundColorProperty, Theme.ChipLight, Theme.CardDark);

            return (BuildMessageRow(bubble, fromUser: false), label);
        }

        // Ответ Визи печатается посимвольно; ввод на время печати блокируется.
        private async Task TypeBotMessageAsync(string text)
        {
            var (bubble, label) = CreateBotBubble(text);
            _messagesPanel.Children.Add(bubble);
            ScrollToEnd();

            _typing = true;
            SetInputEnabled(false);

            if (!Motion.Enabled)
            {
                label.Text = text;
            }
            else
            {
                for (int i = 1; i <= text.Length; i++)
                {
                    label.Text = text.Substring(0, i);
                    if (i % 10 == 0) ScrollToEnd();
                    await Task.Delay(20);
                }
            }

            ScrollToEnd();
            _typing = false;
            SetInputEnabled(true);
        }

        private void AddUserMessage(string text)
        {
            var bubble = BuildBubble(text, fromUser: true);
            _messagesPanel.Children.Add(bubble);
            if (_entrancePlayed) Motion.BubbleIn(bubble, fromRight: true);
            ScrollToEnd();
        }

        private static Grid BuildBubble(string text, bool fromUser)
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
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
                {
                    CornerRadius = new Microsoft.Maui.CornerRadius(20)
                },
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
            }

            return BuildMessageRow(bubble, fromUser);
        }

        private static Grid BuildMessageRow(Border bubble, bool fromUser)
        {
            var avatarLabel = new Label
            {
                Text = fromUser ? "Я" : "В",
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };

            View avatarContent = fromUser && UserAvatarService.CreateImageSource() is ImageSource photo
                ? new Image { Source = photo, Aspect = Aspect.AspectFill }
                : avatarLabel;

            var avatar = new Border
            {
                WidthRequest = 32,
                HeightRequest = 32,
                Padding = 0,
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
                {
                    CornerRadius = new Microsoft.Maui.CornerRadius(16)
                },
                Content = avatarContent,
                VerticalOptions = LayoutOptions.Start
            };

            if (fromUser)
            {
                Theme.BindColor(avatar, Border.BackgroundColorProperty, Theme.ChipLight, Theme.ChipDark);
                Theme.BindColor(avatarLabel, Label.TextColorProperty, Theme.TextLight, Theme.TextDark);
            }
            else
            {
                Theme.BindColor(avatar, Border.BackgroundColorProperty, Theme.AccentSoftLight, Theme.AccentSoftDark);
                Theme.BindColor(avatarLabel, Label.TextColorProperty, Theme.Accent, Theme.Accent);
            }

            var row = new Grid { ColumnSpacing = 8, HorizontalOptions = LayoutOptions.Fill };
            if (fromUser)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Add(bubble, 1, 0);
                row.Add(avatar, 2, 0);
            }
            else
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                row.Add(avatar, 0, 0);
                row.Add(bubble, 1, 0);
            }

            return row;
        }

        private void SetInputEnabled(bool enabled)
        {
            _userInput.IsEnabled = enabled;
            _sendBtn.IsEnabled = enabled;
            _sendBtn.Opacity = enabled ? 1 : 0.55;
        }

        private async void ScrollToEnd()
        {
            TrimBubbles();
            await Task.Delay(40);
            await _scroll.ScrollToAsync(_messagesPanel, ScrollToPosition.End, false);
        }

        // Реплика Визи сохраняется в диалог: переписки должны переживать
        // уход со страницы и закрытие приложения.
        private void SaveVisya(string text, string mood)
        {
            try { MoodlyDataBase.AddChatMessage(_sessionId, "Visya", text, mood); }
            catch { /* переписка не важнее работы приложения */ }
        }

        private void SaveUser(string text)
        {
            try { MoodlyDataBase.AddChatMessage(_sessionId, "User", text, null); }
            catch { }
        }

        // Печатает реплику Визи и сохраняет её в диалог.
        private async Task SayAsync(string text, string mood)
        {
            await TypeBotMessageAsync(text);
            SaveVisya(text, mood);
        }

        // достаёт сохранённые реплики и рисует их обычными пузырями.
        private int RestoreSavedDialogue()
        {
            List<(string Sender, string Text)> saved;
            try { saved = MoodlyDataBase.GetChatHistory(_sessionId, HistoryLimit); }
            catch { return 0; }

            int shown = 0;
            foreach (var (sender, message) in saved)
            {
                if (string.IsNullOrWhiteSpace(message)) continue;
                _messagesPanel.Children.Add(BuildBubble(message, sender == "User"));
                shown++;
            }

            return shown;
        }

        // Панель не растёт бесконечно: самые старые реплики убираем.
        private void TrimBubbles()
        {
            while (_messagesPanel.Children.Count > MaxBubbles)
                _messagesPanel.Children.RemoveAt(0);
        }

        // ---------------- Диалог ----------------

        private async void Send()
        {
            if (_typing) return;

            var text = _userInput.Text?.Trim();
            if (string.IsNullOrEmpty(text)) return;

            AudioService.PlayClick();
            AddUserMessage(text);
            _userInput.Text = string.Empty;

            // Реплика пользователя сохраняется сразу: даже если приложение
            // закроется посреди генерации, начало диалога не потеряется.
            SaveUser(text);

            // Факты о пользователе извлекаем из каждого сообщения, а не только
            // после ответа нейросети — иначе при отказе LLM память пустела.
            TryExtractMemory(text);

            if (_activeModGame != null)
            {
                await HandleModGameAnswerAsync(text);
                return;
            }

            // 1. Мини-игры (если активна).
            var game = VizyaGamesService.Handle(text);
            if (game.HasValue)
            {
                await ShowSpriteAsync("vizya_playful.png");
                await SayAsync(game.Value.Item1, game.Value.Item2);
                _gameStopButton.IsVisible = VizyaGamesService.IsActive;
                await Task.Delay(Motion.Enabled ? 1200 : 0);
                await ShowSpriteAsync(SpriteNormal);
                return;
            }

            // 2. Запрос игры открывает меню выбора; запуск происходит только по кнопке.
            if (IsGameRequest(text))
            {
                if (VizyaGamesService.IsActive)
                {
                    await SayAsync(Loc.Tr("game_none"), "play");
                    return;
                }

                await ShowGameMenuAsync();
                return;
            }

            // 3. Локальная нейросеть.
            _genCts = new CancellationTokenSource();
            var cts = _genCts;

            // Визи «думает».
            await ShowSpriteAsync("vizya_thinks.png");

            // История ДО текущего сообщения: ею засевается беседа, если её
            // придётся пересоздавать. Сама реплика отправляется отдельным ходом,
            // поэтому контекст больше не задваивается.
            var prior = PriorHistory();

            // Ленивая загрузка модели: только при первом обращении к LLM.
            if (!VizyaLlmService.IsReady && VizyaLlmService.CanLoadModel())
            {
                // Предупреждаем, что просыпаемся — загрузка весов занимает время.
                await TypeBotMessageAsync(Loc.Tr("llm_waking"));
            }

            bool ready = await VizyaLlmService.EnsureReadyAsync();
            if (!ready)
            {
                _genCts = null;

                // LLM недоступен: модель не найдена, отключена или платформа не поддерживает.
                await SayFallbackAsync(text);

                // Один раз подсказываем, где лежит модель или почему она не грузится.
                if (!_modelHintShown)
                {
                    if (VizyaLlmService.State == VizyaLlmService.EngineState.NotAvailable)
                    {
                        _modelHintShown = true;
                        await TypeBotMessageAsync(
                            Loc.Tr("llm_not_found_dialog")
                               .Replace("{0}", VizyaLlmService.SuggestedModelFolder));
                    }
                    else if (VizyaLlmService.State == VizyaLlmService.EngineState.InsufficientMemory)
                    {
                        _modelHintShown = true;
                        await TypeBotMessageAsync(Loc.Tr("llm_oom_dialog"));
                    }
                }
                return;
            }

            // Готовим пустой пузырь под потоковый ответ.
            var (bubble, replyLabel) = CreateBotBubble();
            _messagesPanel.Children.Add(bubble);
            _typing = true;
            SetInputEnabled(false);

            var result = await VizyaLlmService.GenerateAsync(
                text,
                prior,
                chunk => MainThread.BeginInvokeOnMainThread(() =>
                {
                    // Генерация идёт в фоновом потоке — текст обновляем в UI.
                    replyLabel.Text += chunk;
                    ScrollToEnd();
                }),
                // Модель повторила прошлый ответ и пытается заново: стираем то,
                // что уже показали, чтобы в пузыре не склеилось два текста.
                () => MainThread.BeginInvokeOnMainThread(() => replyLabel.Text = string.Empty),
                cts.Token);

            _genCts = null;
            _typing = false;
            SetInputEnabled(true);

            if (result != null && !string.IsNullOrWhiteSpace(result.Value.Text))
            {
                string reply = result.Value.Text;
                string mood = ResolveMood(text, result.Value.Mood);

                // Если потоковая выдача не дошла (например, модель вернула только тег),
                // печатаем результат целиком.
                if (string.IsNullOrEmpty(replyLabel.Text))
                    replyLabel.Text = reply;

                SaveVisya(reply, mood);
                ScrollToEnd();

                await ShowSpriteAsync(MoodSprites.GetValueOrDefault(mood, SpriteNormal));

                await Task.Delay(Motion.Enabled ? 1200 : 0);
                await ShowSpriteAsync(SpriteNormal);
            }
            else
            {
                // Генерация не удалась или вернула пустоту — убираем пузырь, запасной ответ.
                if (string.IsNullOrEmpty(replyLabel.Text))
                    _messagesPanel.Children.Remove(bubble);

                await SayFallbackAsync(text);
            }
        }

        private static bool IsGameRequest(string text)
        {
            string normalized = text.ToLowerInvariant();
            return ContainsAny(normalized, "игра", "поигра", "играть", "мини-игр",
                "let's play", "lets play", "play a game", "mini-game", "minigame",
                "давай пагуляем", "пагуляць");
        }

        private async Task ShowGameMenuAsync()
        {
            await ShowSpriteAsync("vizya_playful.png");
            await SayAsync(Loc.Tr("game_menu"), "play");

            var options = new VerticalStackLayout { Spacing = 8 };
            options.Children.Add(Theme.SectionTitle(Loc.Tr("game_title")));

            string[] icons = { "🎭", "🤥", "🔎" };
            for (int i = 1; i <= 3; i++)
            {
                int option = i;
                var button = Theme.GhostButton($"{icons[i - 1]}  {Loc.Tr($"game_opt_{i}")}");
                button.HorizontalOptions = LayoutOptions.Fill;
                button.Clicked += async (_, _) => await SelectGameAsync(option);
                options.Children.Add(button);
            }

            foreach (ModQuiz modGame in ModPackageService.GetMiniGames())
            {
                ModQuiz selectedGame = modGame;
                var button = Theme.GhostButton($"🧩  {selectedGame.Title}");
                button.HorizontalOptions = LayoutOptions.Fill;
                button.Clicked += async (_, _) => await StartModGameAsync(selectedGame);
                options.Children.Add(button);
            }

            var declineButton = Theme.GhostButton(Loc.Tr("game_decline"));
            declineButton.HorizontalOptions = LayoutOptions.Fill;
            declineButton.Clicked += async (_, _) => await DeclineGameAsync();
            options.Children.Add(declineButton);

            _gameOptionsPanel = Theme.Scrim(options, radius: 18, padding: 12);
            _messagesPanel.Children.Add(_gameOptionsPanel);
            ScrollToEnd();
        }

        private async Task SelectGameAsync(int option)
        {
            if (_gameOptionsPanel == null) return;
            RemoveGameOptions();

            string selection = Loc.Tr($"game_opt_{option}");
            AddUserMessage(selection);
            SaveUser(selection);

            await ShowSpriteAsync("vizya_playful.png");
            var gameStart = VizyaGamesService.Start(option.ToString());
            await SayAsync(gameStart.Reply, gameStart.Mood);
            _gameStopButton.IsVisible = VizyaGamesService.IsActive;
            ScrollToEnd();
        }

        private async Task StartModGameAsync(ModQuiz game)
        {
            if (_gameOptionsPanel == null) return;
            RemoveGameOptions();

            AddUserMessage(game.Title);
            SaveUser(game.Title);
            _activeModGame = game;
            _gameStopButton.IsVisible = true;
            await ShowSpriteAsync("vizya_playful.png");
            await SayAsync(game.Question, "play");
        }

        private async Task HandleModGameAnswerAsync(string answer)
        {
            ModQuiz game = _activeModGame!;
            if (ContainsAny(answer.ToLowerInvariant(), "стоп", "хватит", "выход", "закончить игру", "stop", "quit", "end game"))
            {
                await StopGameAsync();
                return;
            }

            bool correct = string.Equals(answer.Trim(), game.Answer, StringComparison.OrdinalIgnoreCase);
            if (correct)
            {
                _activeModGame = null;
                _gameStopButton.IsVisible = false;
                await SayAsync(Loc.Tr("mod_game_correct"), "joy");
                await ShowSpriteAsync(SpriteNormal);
            }
            else
            {
                await SayAsync(Loc.Tr("mod_game_wrong"), "play");
            }
        }

        private async Task DeclineGameAsync()
        {
            if (_gameOptionsPanel == null) return;
            RemoveGameOptions();

            string declineText = Loc.Tr("game_decline");
            AddUserMessage(declineText);
            SaveUser(declineText);
            await SayAsync(Loc.Tr("game_declined"), "calm");
            await ShowSpriteAsync(SpriteNormal);
        }

        private async Task StopGameAsync()
        {
            if (!VizyaGamesService.IsActive && _activeModGame == null) return;

            VizyaGamesService.Stop();
            _activeModGame = null;
            _gameStopButton.IsVisible = false;
            string stopText = Loc.Tr("game_quit");
            AddUserMessage(stopText);
            SaveUser(stopText);
            await ShowSpriteAsync(SpriteNormal);
            await SayAsync(Loc.Tr("game_stop_msg"), "calm");
        }

        private void RemoveGameOptions()
        {
            if (_gameOptionsPanel == null) return;
            _messagesPanel.Children.Remove(_gameOptionsPanel);
            _gameOptionsPanel = null;
        }

        // Запасная реплика на ключевых словах: печатается, сохраняется в диалог,
        // а варианты топика чередуются — иначе Визи твердила бы одно и то же.
        private async Task SayFallbackAsync(string userText)
        {
            var (replyKey, sprite, suggestedMood) = Reply(userText.ToLowerInvariant());
            string mood = ResolveMood(userText, suggestedMood);
            await ShowSpriteAsync(MoodSprites.GetValueOrDefault(mood, sprite));
            await SayAsync(Loc.Tr(replyKey), mood);
            await Task.Delay(Motion.Enabled ? 1200 : 0);
            await ShowSpriteAsync(SpriteNormal);
        }

        private static string ResolveMood(string userText, string suggestedMood)
        {
            string text = userText.ToLowerInvariant();
            string mood = suggestedMood;

            if (ContainsAny(text, "самоуб", "суицид", "покончить с собой", "не хочу жить",
                    "причинить себе вред", "самоповреж", "kill myself", "suicid", "self-harm",
                    "hurt myself", "хачу памерці", "самапашкодж"))
                mood = "intervene";
            else if (ContainsAny(text, "забил на себя", "забила на себя", "забиваю на себя",
                         "не забочусь о себе", "neglect myself", "neglecting myself"))
                mood = "negligent";
            else if (ContainsAny(text, "тревог", "паник", "боюсь", "страшно", "стресс", "нервнича",
                         "anxiet", "panic", "scared", "worried", "nervous", "трыво", "баюся"))
                mood = "scared";
            else if (ContainsAny(text, "устал", "нет сил", "вымот", "хочу спать", "не спал", "выгор",
                         "tired", "exhaust", "no energy", "sleepy", "burnout", "стомл"))
                mood = "tired";
            else if (ContainsAny(text, "груст", "одиноко", "плохо", "обидно", "тоск", "плак", "sad",
                         "lonely", "unhappy", "upset", "cry", "сумна", "самотна"))
                mood = "care";
            else if (ContainsAny(text, "спасибо", "благодар", "рад", "супер", "отлично", "счастлив",
                         "thank", "glad", "great", "happy", "дзякуй", "радас"))
                mood = "joy";
            else if (ContainsAny(text, "поигра", "давай играть", "скучно", "игра", "game", "bored", "play"))
                mood = "play";
            else if (ContainsAny(text, "не понимаю", "непонятно", "что это значит", "как это работает",
                         "confused", "don't understand", "what does that mean"))
                mood = "how";

            if (mood != "intervene" && Random.Shared.NextDouble() < 0.02)
                return "creepy";

            return MoodSprites.ContainsKey(mood) ? mood : "calm";
        }

        private static bool ContainsAny(string text, params string[] phrases)
        {
            foreach (string phrase in phrases)
                if (text.Contains(phrase, StringComparison.Ordinal))
                    return true;

            return false;
        }

        // Последние реплики беседы без текущего сообщения.
        private List<(string Sender, string Text)> PriorHistory()
        {
            try
            {
                var all = MoodlyDataBase.GetChatHistory(_sessionId, 12);
                if (all.Count > 0 && all[all.Count - 1].Sender == "User")
                    all.RemoveAt(all.Count - 1);
                return all;
            }
            catch
            {
                return new List<(string Sender, string Text)>();
            }
        }

        // Пытается извлечь факт из текста пользователя и сохранить в память Визи.
        // Вызывается при каждом сообщении — не только после LLM, чтобы ничего не
        // потерять, если модель не ответила.
        private static void TryExtractMemory(string text)
        {
            string t = text.ToLowerInvariant();

            // Имя: «меня зовут X», «мое имя X», «я [называю себя] X».
            if (ExtractPattern(t, text, out string? name))
            {
                MoodlyDataBase.AddVisyaMemory("personal", name);
                return;
            }

            // Возраст: «мне N лет/года/год».
            if (ExtractAge(t, text, out string? age))
            {
                MoodlyDataBase.AddVisyaMemory("personal", age);
                return;
            }

            // Город: «я из города X», «живу в X», «Я [живу] в X».
            if (ExtractCity(t, text, out string? city))
            {
                MoodlyDataBase.AddVisyaMemory("personal", city);
                return;
            }

            // Работа / учёба: «я работаю X», «учусь на X», «я [работаю/учусь]».
            if (ExtractJob(t, text, out string? job))
            {
                MoodlyDataBase.AddVisyaMemory("personal", job);
                return;
            }
        }

        private static bool ExtractPattern(string lower, string original, out string? result)
        {
            result = null;
            if (lower.Contains("меня зовут"))
            {
                int start = lower.IndexOf("зовут") + 5;
                if (start < original.Length)
                    result = original.Substring(start).Trim();
            }
            else if (lower.Contains("мое имя") || lower.Contains("моё имя"))
            {
                int start = lower.IndexOf("имя") + 3;
                if (start < original.Length)
                    result = original.Substring(start).Trim();
            }
            else if (lower.Contains("я называ"))
            {
                int start = lower.IndexOf("себя") + 4;
                if (start < original.Length)
                    result = original.Substring(start).Trim();
            }

            if (result != null && result.Length < 80 && !IsStopWord(result))
                result = CleanName(result);

            return result != null && result.Length > 0;
        }

        private static bool ExtractAge(string lower, string original, out string? result)
        {
            result = null;
            if (lower.Contains("мне лет"))
            {
                int start = lower.IndexOf("мне ") + 4;
                string rest = original.Substring(start).Trim();
                string num = rest.Split()[0];
                if (int.TryParse(num, out int _))
                    result = $"{num} лет";
            }
            else if (lower.Contains("мне ") && (lower.Contains(" года") || lower.Contains(" год")))
            {
                int start = lower.IndexOf("мне ") + 4;
                string rest = original.Substring(start).Trim();
                string num = rest.Split()[0];
                if (int.TryParse(num, out int _))
                {
                    string suffix = lower.IndexOf(" года") > -1 ? "года" : "год";
                    result = $"{num} {suffix}";
                }
            }

            return result != null && result.Length < 15;
        }

        private static bool ExtractCity(string lower, string original, out string? result)
        {
            result = null;
            if (lower.Contains("я из"))
            {
                int start = lower.IndexOf("из ") + 3;
                if (start < original.Length)
                    result = original.Substring(start).Trim();
            }
            else if (lower.Contains("живу в"))
            {
                int start = lower.IndexOf("в") + 1;
                if (start < original.Length)
                    result = original.Substring(start).Trim();
            }

            if (result != null && result.Length < 60 && !IsStopWord(result))
                result = CleanName(result);

            return result != null && result.Length > 0;
        }

        private static bool ExtractJob(string lower, string original, out string? result)
        {
            result = null;
            if (lower.Contains("я работаю"))
            {
                int start = lower.IndexOf("работаю") + 7;
                if (start < original.Length)
                    result = original.Substring(start).Trim();
            }
            else if (lower.Contains("я учусь") || lower.Contains("учусь на"))
            {
                int start = lower.Contains("учусь на")
                    ? lower.IndexOf("учусь на") + 6
                    : lower.IndexOf("учусь") + 5;
                if (start < original.Length)
                    result = original.Substring(start).Trim();
            }

            if (result != null && result.Length < 80 && !IsStopWord(result))
                result = CleanName(result);

            return result != null && result.Length > 0;
        }

        // Отсекает мусор вроде «.» , «!» , «и ещё X».
        private static string CleanName(string s)
        {
            s = s.Trim('.').Trim('!').Trim('?').Trim(',').Trim();
            // Убрать придаточные: «. и ещё студент» → «. и ещё» отсекается
            int andIdx = s.IndexOf(" и ещё ");
            if (andIdx > 0) s = s.Substring(0, andIdx).Trim();

            return s;
        }

        // Стоп-слова — слишком короткие или шаблонные фразы для памяти.
        private static bool IsStopWord(string s)
        {
            s = s.Trim();
            if (s.Length < 2) return true;
            // Не хранить «», «.», «!!!».
            if (s.All(c => char.IsPunctuation(c) || char.IsWhiteSpace(c))) return true;
            return false;
        }

        // Ключевые слова всех трёх языков, чтобы Визя понимала пользователя
        // на любом из них; ответ печатается на текущем языке интерфейса.
        // У каждой темы несколько запасных реплик и своё настроение-спрайт.
        private static readonly (string[] Keys, string[] Replies, string Sprite, string Mood)[] Topics =
        {
            (new[] { "устал", "тяжело", "нет сил", "вымот", "спать хочу", "сообща",
                     "стомл", "цяжка", "няма сіл", "змотаны", "спаць",
                     "tired", "exhaust", "no energy", "drained", "sleepy" },
             new[] { "bot_reply_tired", "bot_reply_tired2" }, "vizya_tired.png", "tired"),

            (new[] { "тревог", "стресс", "паник", "боюсь", "волну", "страшно", "нерв",
                     "трыво", "стрэс", "панік", "баюся", "хвалю", "страшна",
                     "anxiet", "stress", "panic", "scared", "worried", "nervous" },
             new[] { "bot_reply_anxious", "bot_reply_anxious2" }, "vizya_scared.png", "scared"),

            (new[] { "грустно", "плохо", "обид", "тоск", "плак", "одиноко", "тягот",
                     "сумна", "дрэнна", "крыўд", "туга", "плач", "самотна",
                     "sad", "unhappy", "upset", "cry", "awful", "lonely" },
             new[] { "bot_reply_sad", "bot_reply_sad2" }, "vizya_caring.png", "care"),

            (new[] { "хорош", "рад", "супер", "отлично", "приятн", "люблю", "смешн", "молодец",
                     "добра", "радас", "выдатна", "прыемн", "каха", "смешна",
                     "good", "great", "glad", "love", "nice", "wonderful", "happy" },
             new[] { "bot_reply_happy", "bot_reply_happy2" }, "vizya_happy.png", "joy"),

            (new[] { "не спал", "бессон", "перегруз", "усталость", "много дел", "запар", "выгор",
                     "не спаў", "бессан", "перагруз", "шмат спраў",
                     "didn't sleep", "insomnia", "overload", "no sleep", "burnout" },
             new[] { "bot_reply_overload", "bot_reply_overload2" }, "vizya_tired.png", "tired"),

            (new[] { "спасибо", "спасиб", "благодар", "дзякуй", "падзяк",
                    "thank", "thanks", "thank you" },
             new[] { "bot_reply_thanks" }, "vizya_caring.png", "care"),

            (new[] { "привет", "здравств", "добрый день", "доброе утро", "доброй вечер", "хай ", "хэй", "салют", "как дела", "здарова", "прив",
                     "прывітанне", "вітанне", "добры дзень", "добрай раніцы", "як справы", "прыв",
                     "hello", "hi ", "hey", "how are you", "greetings" },
             new[] { "bot_reply_hello", "bot_reply_hello2" }, "vizya_playful.png", "play"),

            (new[] { "что ты умеешь", "что ты можешь", "зачем ты", "кто ты", "расскажи о себе", "твои возможности", "помочь", "помощь", "подскаж", "совет", "что делать", "как мне",
                     "што ты ўмееш", "навошта ты", "хто ты", "раскажы пра сябе", "дапамога", "парад",
                     "what can you", "what do you", "who are you", "help", "advise", "advice", "suggestion" },
             new[] { "bot_reply_help", "bot_reply_capabilities", "bot_reply_about" },
             "vizya_thinks.png", "think"),

            (new[] { "игра", "играть", "поигра", "мини-игр", "нудно", "скучно", "развлеч",
                     "гуля", "разваж", "нудна", "скучна",
                     "game", "play", "bored", "fun", "entertain" },
             new[] { "bot_reply_bored" }, "vizya_playful.png", "play")
        };

        // Последняя реплика каждой темы, чтобы следующая не совпала с ней.
        private static readonly Dictionary<int, int> TopicIndex = new();

        private static (string ReplyKey, string Sprite, string Mood) Reply(string text)
        {
            for (int i = 0; i < Topics.Length; i++)
            {
                var topic = Topics[i];
                foreach (var key in topic.Keys)
                {
                    if (!text.Contains(key)) continue;

                    // Берём следующий вариант, избегая повтора подряд.
                    int idx = TopicIndex.TryGetValue(i, out var last)
                        ? (last + 1) % topic.Replies.Length
                        : 0;
                    TopicIndex[i] = idx;

                    return (topic.Replies[idx], topic.Sprite, topic.Mood);
                }
            }

            // Ни одна тема не подошла: чередуем общие реплики.
            int def = TopicIndex.TryGetValue(-1, out var d) ? (d + 1) % 3 : 0;
            TopicIndex[-1] = def;
            string[] defaults = { "bot_reply_default", "bot_reply_default2", "bot_reply_default3" };
            return (defaults[def], "vizya_thinks.png", "think");
        }
    }
}
