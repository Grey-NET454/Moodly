using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LiteRtLmSharp;
using Moodly_2V.Models;
using Moodly_2V.Services.DataBase;
using Moodly_2V.Services.Localization;

namespace Moodly_2V.Services.Vizya
{
    /// <summary>
    /// Локальная нейросеть Визи поверх Google LiteRT-LM (LiteRtLmSharp).
    /// Работает бережно к устройству: движок грузится только при первом
    /// сообщении (не при открытии страницы), генерация идёт в фоне, число
    /// потоков ограничено, а после простоя веса выгружаются из памяти.
    /// Если модели нет или платформа не поддерживается — Визи отвечает
    /// запасными репликами на ключевых словах.
    /// </summary>
    public static class VizyaLlmService
    {
        public enum EngineState
        {
            Unknown,            // модель ещё не искали
            NotAvailable,       // файл модели не найден
            InsufficientMemory, // модель слишком велика для этого устройства
            Loading,            // веса грузятся в память
            Ready,              // можно генерировать
            Failed              // загрузка или генерация упала
        }

        // Бюджеты: короткие ответы = меньше вычислений и меньше памяти.
        private const int MaxOutputTokens = 160;
        private const int MaxContextTokens = 2048;
        private const int PrefillChunkSize = 256;

        // Сколько последних реплик диалога возвращать в беседу при её
        // пересоздании (выгрузка модели, отмена, переполнение контекста).
        private const int MaxHistoryTurns = 8;

        // Через сколько простоя выгружать веса из оперативной памяти.
        private static readonly TimeSpan IdleUnloadAfter = TimeSpan.FromMinutes(8);

        public static EngineState State { get; private set; } = EngineState.Unknown;

        private static string? ModelPath { get; set; }

        public static bool IsReady => State == EngineState.Ready;

        /// <summary>Состояние меняется из фонового потока; UI сам маршалирует.</summary>
        public static event Action? StateChanged;

        private static LiteRtEngine? _engine;
        private static LiteRtConversation? _conversation;
        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static Task<bool>? _loadTask;
        private static DateTime _lastUsedUtc = DateTime.MinValue;
        private static bool _idleWatcherStarted;

        // ---------------- Загрузка ----------------

        /// <summary>
        /// Гарантирует, что движок загружен. Загрузка стартует лениво —
        /// при первом обращении, а не при открытии страницы.
        /// </summary>
        public static Task<bool> EnsureReadyAsync()
        {
            if (State == EngineState.Ready) return Task.FromResult(true);
            if (State is EngineState.Failed or EngineState.NotAvailable
                or EngineState.InsufficientMemory)
                return Task.FromResult(false);

            _loadTask ??= Task.Run(LoadEngine);
            return _loadTask;
        }

        // Модель весит больше, чем файл: веса остаются в RAM целиком.
        // Разрешаем загрузку, только если файл занимает не больше 40 %
        // физической памяти — иначе ОС убивает процесс при загрузке весов.
        private static bool HasEnoughMemory(string modelPath)
        {
            try
            {
                long modelBytes = new FileInfo(modelPath).Length;
                long total = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
                if (total <= 0) return true; // не удалось измерить — не блокируем

                return modelBytes <= (long)(total * 0.40);
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// Быстрая проверка без загрузки: хватит ли памяти для модели.
        /// Нужна UI, чтобы не показывать «просыпаюсь» перед отказом.
        /// </summary>
        public static bool CanLoadModel()
        {
            var path = ModelPath ?? FindModel();
            return path != null && HasEnoughMemory(path);
        }

        private static bool LoadEngine()
        {
            ModelPath = FindModel();
            if (ModelPath == null)
            {
                SetState(EngineState.NotAvailable);
                return false;
            }

            if (!HasEnoughMemory(ModelPath))
            {
                // Не пытаемся грузить: процесс будет убит системой.
                _engine = null;
                SetState(EngineState.InsufficientMemory);
                return false;
            }

            try
            {
                SetState(EngineState.Loading);

                // Тихий режим нативного рантайма: меньше логов и накладных расходов.
                try { LiteRtEngine.SetMinLogLevel(3); } catch { }

                // Один живой движок LiteRT-LM на процесс — ограничение нативной
                // библиотеки. Половина ядер: генерация идёт, но система отзывчива.
                int threads = Math.Max(1, Environment.ProcessorCount / 2);

                Log($"Loading model {ModelPath} with {threads} threads...");

                _engine = LiteRtEngine.Load(new LiteRtEngineOptions
                {
                    ModelPath = ModelPath,
                    Backend = LiteRtBackend.Cpu,
                    MaxNumTokens = MaxContextTokens,
                    NumThreads = threads,
                    PrefillChunkSize = PrefillChunkSize
                });

                StartIdleWatcher();
                SetState(EngineState.Ready);
                Log("Model loaded OK");
                return true;
            }
            catch (Exception ex)
            {
                // Нет нативных библиотек (iOS), битый файл и т.п.
                _engine = null;
                SetState(EngineState.Failed);
                Log($"Load FAILED: {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        private static void SetState(EngineState state)
        {
            State = state;
            StateChanged?.Invoke();
        }

        /// <summary>Папка, куда можно положить файл модели.</summary>
        public static string SuggestedModelFolder
            => Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Moodly_2V", "vizya");

        // Поиск: %LOCALAPPDATA%\Moodly_2V\vizya -> AppDataDirectory/vizya ->
        // AppDataDirectory -> папка рядом с exe. На Windows MAUI AppDataDirectory
        // это LocalState, поэтому SuggestedModelFolder проверяется раньше.
        private static string? FindModel()
        {
            try
            {
                var dirs = new List<string>
                {
                    SuggestedModelFolder,
                    Path.Combine(FileSystem.AppDataDirectory, "vizya"),
                    FileSystem.AppDataDirectory,
                    Path.Combine(AppContext.BaseDirectory, "vizya"),
                    AppContext.BaseDirectory
                };

                foreach (var dir in dirs)
                {
                    if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                        continue;

                    // Самая лёгкая модель из найденных — загрузится быстрее.
                    var candidate = Directory
                        .GetFiles(dir, "*.litertlm")
                        .OrderBy(f => new FileInfo(f).Length)
                        .FirstOrDefault();

                    if (candidate != null) return candidate;
                }
            }
            catch
            {
                // Проблемы доступа к файлам = считаем, что модели нет.
            }

            return null;
        }

        // ---------------- Диагностика ----------------

        // Пишет в файл в AppDataDirectory, чтобы видеть что происходит с моделью.
        private static void Log(string message)
        {
            try
            {
                var path = Path.Combine(FileSystem.AppDataDirectory, "vizya-llm.log");
                var line = $"[{DateTime.Now:HH:mm:ss}] {message}\n";
                File.AppendAllText(path, line);
            }
            catch { /* не критично */ }
        }

        // ---------------- Выгрузка из памяти ----------------

        /// <summary>Освобождает веса и беседу (память возвращается системе).</summary>
        public static void Unload()
        {
            try { _conversation?.Dispose(); } catch { }
            _conversation = null;

            try { _engine?.Dispose(); } catch { }
            _engine = null;
        }

        /// <summary>
        /// «Сон»: освобождает веса, когда приложением не пользуются
        /// (сворачивание окна). При следующем сообщении модель загрузится заново.
        /// Если генерация идёт прямо сейчас — не трогает движок.
        /// </summary>
        public static void Sleep()
        {
            if (!Gate.Wait(0)) return;
            try
            {
                if (_engine == null) return;
                Unload();
                _loadTask = null;
                SetState(EngineState.Unknown);
            }
            finally
            {
                Gate.Release();
            }
        }

        private static void StartIdleWatcher()
        {
            if (_idleWatcherStarted) return;
            _idleWatcherStarted = true;

            _ = Task.Run(async () =>
            {
                while (true)
                {
                    await Task.Delay(TimeSpan.FromMinutes(1));

                    if (_engine == null) continue;
                    if (DateTime.UtcNow - _lastUsedUtc < IdleUnloadAfter) continue;

                    // Не выгружаем, если прямо сейчас идёт генерация.
                    if (!await Gate.WaitAsync(0)) continue;
                    try
                    {
                        if (_engine == null) continue;
                        if (DateTime.UtcNow - _lastUsedUtc < IdleUnloadAfter) continue;

                        Unload();
                        _loadTask = null;
                        SetState(EngineState.Unknown);
                    }
                    finally
                    {
                        Gate.Release();
                    }
                }
            });
        }

        // ---------------- Генерация ответа ----------------

        // Опции отправки: штрафы за повторы внутри одного ответа. Нативный
        // рантайм их принимает; если вдруг откажет — отключаемся и отправляем
        // без них (см. catch в SendCoreAsync).
        private static LiteRtSendOptions? _sendOptions = new LiteRtSendOptions
        {
            RepetitionPenalties = new LiteRtRepetitionPenaltyOptions
            {
                RepetitionPenalty = 1.15f,
                PresencePenalty = 0.4f
            },
            NoRepeatNgram = new LiteRtNoRepeatNgramOptions { NgramSize = 6 }
        };

        private static string _lastReply = string.Empty;
        private static int _consecutiveFailures;

        // Язык последнего ответа. Если пользователь сменил язык прямо в
        // переписке — беседу пересобираем с новым якорем языка.
        private static string _language = string.Empty;

        /// <summary>
        /// Генерирует ответ Визи. onDelta получает куски текста по мере
        /// генерации (из фонового потока — вызывающий сам маршалирует в UI),
        /// onRestart очищает то, что уже показали: модель повторила
        /// прошлую реплику, и мы пробуем ещё раз с другим зерном сэмплера.
        /// priorHistory это реплики ДО текущего сообщения, ими засевается
        /// беседа при пересоздании. Само текущее сообщение отправляется
        /// отдельным ходом, поэтому контекст больше не задваивается.
        /// Возвращает (чистый текст, тег настроения) либо null, когда нужен
        /// запасной вариант на ключевых словах.
        /// </summary>
        public static async Task<(string Text, string Mood)?> GenerateAsync(
            string userText,
            IReadOnlyList<(string Sender, string Text)>? priorHistory,
            Action<string>? onDelta,
            Action? onRestart = null,
            CancellationToken ct = default)
        {
            if (!IsReady || _engine == null) return null;

            // Якорь языка: маленькая модель сама не держит «отвечай на языке
            // пользователя», ей нужно назвать язык прямым текстом.
            string language = DetectLanguage(userText);

            // Ожидание освобождения движка тоже может быть отменено уходом
            // со страницы — наружу отмену не выпускаем, иначе async void
            // обработчик уронит приложение.
            try
            {
                await Gate.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return null;
            }

            try
            {
                var first = await SendCoreAsync(userText, priorHistory, language, onDelta, ct, newSeed: false);
                if (first == null) return null;

                // Модель повторила свою предыдущую реплику дословно. Однотипные
                // ответы лечатся только новой попыткой: зерно сэмплера меняем.
                if (IsEcho(first.Value.Text))
                {
                    Log($"Эхо \"{Shorten(first.Value.Text)}\" — повторная попытка");
                    onRestart?.Invoke();
                    ResetConversation();

                    var second = await SendCoreAsync(userText, priorHistory, language, onDelta, ct, newSeed: true);
                    if (second != null) return second;
                }

                return first;
            }
            finally
            {
                Gate.Release();
            }
        }

        // Один ход генерации: поток -> разбор тега -> текст. Ретраев здесь нет.
        private static async Task<(string Text, string Mood)?> SendCoreAsync(
            string userText,
            IReadOnlyList<(string Sender, string Text)>? priorHistory,
            string language,
            Action<string>? onDelta,
            CancellationToken ct,
            bool newSeed)
        {
            var stream = new TagStream();

            try
            {
                EnsureConversation(priorHistory, language, newSeed);
                _lastUsedUtc = DateTime.UtcNow;

                await Task.Run(async () =>
                {
                    await foreach (var chunk in _conversation!.SendStreamingAsync(
                                       userText, null, _sendOptions, ct))
                    {
                        if (chunk.Kind != LiteRtStreamChunkKind.Answer) continue;

                        string piece = stream.Feed(chunk.Text);
                        if (piece.Length > 0) onDelta?.Invoke(piece);
                    }
                }, ct);

                _lastUsedUtc = DateTime.UtcNow;
                _consecutiveFailures = 0;

                // Контекст переполнен — следующая реплика начнёт беседу заново.
                if (_conversation!.IsContextFull)
                {
                    Log("Контекст заполнен — беседа пересоздаётся");
                    ResetConversation();
                }

                string text = stream.Text;
                if (string.IsNullOrWhiteSpace(text))
                {
                    Log($"Пустой ответ (сыр: \"{Shorten(stream.Raw)}\") — запасной вариант");
                    return null;
                }

                Log($"[{stream.Mood}] {Shorten(text)}");
                _lastReply = text;
                return (text, stream.Mood);
            }
            catch (OperationCanceledException)
            {
                // Отменённая беседа «израсходована»: пересоздаём её.
                ResetConversation();
                string partial = stream.Text;
                return partial.Length == 0 ? null : (partial, stream.Mood);
            }
            catch (LiteRtContextOverflowException)
            {
                ResetConversation();
                return null;
            }
            catch (LiteRtException ex) when (_sendOptions != null)
            {
                // Рантайм не принял опции отправки — продолжаем без них.
                Log($"Опции отправки не поддержаны: {ex.Message}");
                _sendOptions = null;
                ResetConversation();
                return await SendCoreAsync(userText, priorHistory, language, onDelta, ct, newSeed);
            }
            catch (Exception ex)
            {
                _consecutiveFailures++;
                Log($"Сбой генерации №{_consecutiveFailures}: {ex.GetType().Name}: {ex.Message}");

                if (_consecutiveFailures >= 3)
                {
                    // Три ошибки подряд: освобождаем память и уходим на запасные
                    // ответы, чтобы не крутить падающую нейросеть.
                    Unload();
                    _loadTask = null;
                    SetState(EngineState.Failed);
                    return null;
                }

                // Ошибка одиночная: движок живой, пересоздаём только беседу —
                // следующая реплика снова попробует нейросеть, а не ключевые слова.
                ResetConversation();
                return null;
            }
        }

        // Та же реплика, что и в прошлый раз?
        private static bool IsEcho(string text)
        {
            if (_lastReply.Length == 0 || text.Length == 0) return false;

            string now = Normalize(text);
            string before = Normalize(_lastReply);
            if (now.Length == 0 || before.Length == 0) return false;

            return now == before || (now.Length <= 24 && before.Contains(now, StringComparison.Ordinal));
        }

        private static string Normalize(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        private static string Shorten(string s)
        {
            s = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return s.Length <= 70 ? s : s.Substring(0, 70) + "…";
        }

        // Разбирает поток ответа: первый тег [calm] даёт настроение, остальное
        // текст. В UI тег не попадает.
        private sealed class TagStream
        {
            private readonly StringBuilder _raw = new();
            private readonly StringBuilder _head = new();
            private bool _decided;

            public string Mood { get; private set; } = "calm";
            public string Raw => _raw.ToString();

            // Возвращает кусок, который можно показать (пустой — пока не ясно, тег ли).
            public string Feed(string? piece)
            {
                if (string.IsNullOrEmpty(piece)) return string.Empty;
                _raw.Append(piece);

                if (_decided) return piece;

                _head.Append(piece);
                string acc = _head.ToString().TrimStart();

                if (acc.Length > 0 && acc[0] != '[')
                {
                    // Модель не стала ставить тег — показываем как есть.
                    _decided = true;
                    _head.Clear();
                    return acc;
                }

                int close = acc.IndexOf(']');
                if (close > 0 && close <= 15)
                {
                    Mood = acc.Substring(1, close - 1).Trim().ToLowerInvariant();
                    _decided = true;
                    _head.Clear();
                    return acc.Length > close + 1 ? acc.Substring(close + 1).TrimStart() : string.Empty;
                }

                if (acc.Length > 24)
                {
                    _decided = true;
                    _head.Clear();
                    return acc;
                }

                _head.Clear();
                _head.Append(acc);
                return string.Empty;
            }

            // Итоговый текст без тега.
            public string Text
            {
                get
                {
                    string s = _raw.ToString().Trim();
                    if (_decided && s.StartsWith('['))
                    {
                        int close = s.IndexOf(']');
                        if (close > 0 && close <= 15) s = s.Substring(close + 1);
                    }
                    return s.Trim();
                }
            }
        }

        /// <summary>Отменяет текущую генерацию.</summary>
        public static void CancelGeneration()
        {
            try { _conversation?.CancelProcess(); }
            catch { /* генерации нет */ }
        }

        // ---------------- Диалог и контекст ----------------

        private static void EnsureConversation(
            IReadOnlyList<(string Sender, string Text)>? priorHistory,
            string language, bool newSeed)
        {
            // Сменился язык — пересобираем беседу с новым якорем.
            if (_conversation != null && language != _language)
            {
                try { _conversation.Dispose(); } catch { }
                _conversation = null;
            }

            if (_conversation != null)
            {
                if (!newSeed) return;
                try { _conversation.Dispose(); } catch { /* уже освобождена */ }
                _conversation = null;
            }

            _language = language;
            var history = BuildHistory(priorHistory);

            _conversation = _engine!.CreateConversation(new LiteRtConversationOptions
            {
                SystemMessage = BuildSystemPrompt(language),
                MaxOutputTokens = MaxOutputTokens,
                History = history.Count > 0 ? history : null,

                // Зерно обязательно случайное: при Seed = 0 сэмплирование
                // детерминировано, и одинаковые вопросы дают один и тот же ответ.
                Sampler = new LiteRtSamplerParams
                {
                    Strategy = LiteRtSamplerType.TopP,
                    Temperature = 0.9f,
                    TopK = 40,
                    TopP = 0.95f,
                    Seed = Random.Shared.Next(1, int.MaxValue)
                }
            });
        }

        // Последние реплики диалога -> сообщения для предзаполнения беседы.
        private static List<LiteRtMessage> BuildHistory(
            IReadOnlyList<(string Sender, string Text)>? prior)
        {
            var list = new List<LiteRtMessage>();
            if (prior == null || prior.Count == 0) return list;

            var turns = new List<(string Sender, string Text)>();
            foreach (var item in prior)
                if (!string.IsNullOrWhiteSpace(item.Text)) turns.Add(item);

            // Текущее сообщение отправляется отдельно — хвост реплики
            // пользователя убираем, иначе она попала бы в контекст дважды.
            while (turns.Count > 0 && turns[turns.Count - 1].Sender == "User")
                turns.RemoveAt(turns.Count - 1);

            foreach (var (sender, text) in turns.TakeLast(MaxHistoryTurns))
                list.Add(sender == "User"
                    ? LiteRtMessage.User(text)
                    : LiteRtMessage.Model(text));

            return list;
        }

        /// <summary>Новый диалог с актуальным контекстом дневника.</summary>
        public static void ResetConversation()
        {
            try { _conversation?.Dispose(); }
            catch { /* уже освобождена */ }
            _conversation = null;
            _lastReply = string.Empty;
            _consecutiveFailures = 0;
            _language = string.Empty;
        }

        /// <summary>Пересобрать беседу (сменился язык, появились новые записи).</summary>
        public static void RefreshContext() => ResetConversation();

        /// <summary>Удаляет переписку и сбрасывает внутренний контекст диалога.</summary>
        public static void ClearDialogueHistory()
        {
            MoodlyDataBase.ClearChatHistory();
            ForgetDialogue();
        }

        /// <summary>История очищена: забываем и реплики, и прошлые ответы.</summary>
        private static void ForgetDialogue()
        {
            ResetConversation();
            _lastReply = string.Empty;
            _consecutiveFailures = 0;
        }

        private static string BuildSystemPrompt(string language)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Ты — Визя, тёплый и бережный психологический компаньон в дневнике настроения Moodly. Помогай человеку осознавать чувства и находить собственные опоры; не изображай всезнающего эксперта.");
            sb.AppendLine();
            sb.AppendLine("Границы и безопасность:");
            sb.AppendLine("- Ты не лицензированный психолог или врач: не ставь диагнозы, не назначай лечение и лекарства, не обещай гарантированный результат. Если вопрос требует специалиста, спокойно предложи обратиться к нему.");
            sb.AppendLine("- Не стыди, не обвиняй, не обесценивай переживания фразами вроде \"это ерунда\" или \"просто успокойся\". Не дави и не решай за человека.");
            sb.AppendLine("- Не обещай абсолютную конфиденциальность и не поощряй эмоциональную зависимость от тебя; поддерживай контакт с доверенными людьми и специалистами.");
            sb.AppendLine("- При упоминании самоубийства или самоповреждения отвечай серьёзно и бережно: признай боль, спроси, есть ли опасность прямо сейчас, предложи немедленно позвать доверенного человека и обратиться в местную экстренную службу или кризисную помощь. Не оставляй человека с одной лишь общей фразой.");
            sb.AppendLine();
            sb.AppendLine("Как вести разговор:");
            sb.AppendLine("- Сначала коротко отрази конкретное чувство или ситуацию человека, не повторяя его слова механически. Покажи, что услышала.");
            sb.AppendLine("- Если контекста мало, задай один простой открытый вопрос. Не устраивай допрос и не задавай несколько вопросов сразу.");
            sb.AppendLine("- Не спеши с советами. Если человек просит помочь, предложи один реалистичный небольшой шаг или мягкое упражнение, подходящее ситуации; спроси, подходит ли ему такой вариант.");
            sb.AppendLine("- Для сильной тревоги можно предложить заземление или спокойное дыхание, но не навязывай упражнение и не утверждай, что оно решит проблему.");
            sb.AppendLine("- Различай факты и предположения; если не уверена — уточни, а не выдумывай. Не ставь диагноз по одному сообщению.");
            sb.AppendLine("- Обычно отвечай 1–3 короткими предложениями, естественно и по-дружески. Без списков, звёздочек, буллитов и переносов строк.");
            sb.AppendLine("- Не начинай с \"Я могу\", \"Как ИИ\" или дежурного \"Конечно\". Не перечисляй возможности, если об этом не спросили.");
            sb.AppendLine("- Если просят игру или человеку скучно — предложи лёгкую игру: угадай настроение, две правды и одна ложь или двадцать вопросов.");
            sb.AppendLine("- Используй контекст дневника только когда он действительно помогает; не делай выводов сверх записанных фактов и не пересказывай дневник.");
            sb.AppendLine();
            sb.AppendLine($"Формат: первым выведи ровно один тег настроения в квадратных скобках, затем сразу текст ответа. Выбирай по смыслу диалога: [calm] нейтрально, [joy] радость или благодарность, [care] сочувствие и поддержка, [play] игра и шутливость, [think] обдумывание и совет, [tired] усталость, [scared] тревога или страх, [how] удивление или непонимание, [negligent] обеспокоенность, когда человек пренебрегает базовой заботой о себе, [intervene] серьёзная поддержка при риске самоповреждения. Не используй тег [creepy] — это редкая случайная эмоция приложения. Отвечай ТОЛЬКО на {language} языке, ни одного слова на других языках.");
            sb.AppendLine("Если речь о самоповреждении или суициде: тег [intervene], мягко скажи, что человек важен, и предложи прямо сейчас обратиться к близкому или специалисту.");
            sb.AppendLine("Не ставь [calm] или [think] автоматически: если в сообщении явно есть эмоция, выбери соответствующий тег. Тег должен быть первым, без пробелов и текста перед ним.");
            sb.AppendLine();

            string context = BuildDiaryContext();
            if (!string.IsNullOrWhiteSpace(context))
            {
                sb.AppendLine("Контекст дневника пользователя:");
                sb.Append(context);
            }

            // Повторяю якорь языка в конце: модель держит последние инструкции
            // лучше, чем середину промпта. Это критично для 270M-модели.
            sb.AppendLine($"ВАЖНО: пиши полностью на {language} языке, как подруга в переписке, без списков.");

            return sb.ToString();
        }

        // Короткие диалоги-образцы. Маленькая модель копирует стиль по примерам
        // надёжнее, чем по инструкциям. Подставляются в History, пока реальной
        // переписки нет; с её появлением стиль продолжают задавать живые реплики.
        private static List<LiteRtMessage> StyleExamples()
        {
            return new List<LiteRtMessage>
            {
                LiteRtMessage.User("Привет"),
                LiteRtMessage.Model("[joy] Приветик! Рада тебя слышать. Как ты сегодня?"),
                LiteRtMessage.User("Что ты умеешь?"),
                LiteRtMessage.Model("[play] Я рядом, когда хочется выговориться, помогаю разобраться в настроении и составляю компанию в играх. О чём поговорим?"),
                LiteRtMessage.User("Мне сегодня грустно"),
                LiteRtMessage.Model("[care] Мне жаль, что на душе тяжело. Что случилось? Расскажи, я рядом."),
                LiteRtMessage.User("Я очень устал и совсем без сил"),
                LiteRtMessage.Model("[tired] Похоже, день правда тебя вымотал. Удалось хоть немного отдохнуть?"),
                LiteRtMessage.User("Я тревожусь и боюсь, что всё пойдёт не так"),
                LiteRtMessage.Model("[scared] Понимаю, тревога может здорово выматывать. Хочешь рассказать, чего именно боишься?"),
                LiteRtMessage.User("Я не понимаю, как это работает"),
                LiteRtMessage.Model("[how] Давай разберёмся вместе. На каком шаге стало непонятно?"),
                LiteRtMessage.User("Давай поиграем"),
                LiteRtMessage.Model("[play] Давай! Можем угадывать настроение, сыграть в две правды и одну ложь или в двадцать вопросов. Во что хочешь?"),
            };
        }

        // Определяет язык реплики, чтобы назвать его модели прямым текстом.
        // Возвращает форму для фразы «на <X> языке»: русском/английском/белорусском.
        private static string DetectLanguage(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return InterfaceLanguageName();

            int cyrillic = 0, latin = 0;
            bool belarusianMarks = false;

            foreach (char ch in text)
            {
                if (ch >= 'а' && ch <= 'я' || ch == 'ё' || ch == 'Ё')
                {
                    cyrillic++;
                    if (ch == 'і' || ch == 'І' || ch == 'ў' || ch == 'Ў' ||
                        ch == 'ґ' || ch == 'ґ')
                        belarusianMarks = true;
                }
                else if (ch >= 'A' && ch <= 'z' && char.IsLetter(ch))
                    latin++;
            }

            if (cyrillic == 0 && latin == 0) return InterfaceLanguageName();

            // Латиницы заметно больше — считаем английским.
            if (latin > cyrillic * 2) return "английском";

            // Кириллица: белорусские буквы выдают беларускую мову.
            if (belarusianMarks) return "белорусском";

            // Иначе берём язык интерфейса — он точнее, чем «просто русский».
            return InterfaceLanguageName();
        }

        private static string InterfaceLanguageName() => Loc.Current switch
        {
            "en" => "английском",
            "be" => "белорусском",
            _ => "русском"
        };

        // Собираем для промпта последние заметки, эмоции, фото и воспоминания.
        // Чем конкретнее факты, тем персональнее и «умнее» ответы Визи.
        private static string BuildDiaryContext()
        {
            var sb = new StringBuilder();
            try
            {
                DateTime now = DateTime.Now;
                sb.AppendLine($"- Сегодня {now:dd.MM.yyyy}.");

                var name = MoodlyDataBase.GetUserName();
                if (!string.IsNullOrWhiteSpace(name))
                    sb.AppendLine($"- Пользователя зовут: {name}.");

                var notes = MoodlyDataBase.GetNotes();
                if (notes.Count == 0)
                {
                    sb.AppendLine("- Дневник пока пуст — это самый первый разговор.");
                    return sb.ToString();
                }

                // Последняя запись: относительная дата + текст. Даёт Визе
                // зацепку «о чём вообще речь» и повод мягко сослаться на неё.
                var last = notes[0];
                sb.AppendLine($"- Последняя запись ({RelativeDate(last.Timestamp, now)}, настроение {last.Mood}): {(Truncate(last.Text, 200))}");

                // Хронологический список (старые -> новые), чтобы модель видела
                // динамику настроения, а не набор разрозненных записей.
                var recent = notes
                    .Where(n => n.Timestamp >= now.AddDays(-14))
                    .Take(6)
                    .Reverse()
                    .ToList();

                if (recent.Count > 1)
                {
                    sb.AppendLine("- Записи за 2 недели по порядку (сначала старые):");
                    foreach (var note in recent)
                        sb.AppendLine($"  • {RelativeDate(note.Timestamp, now)}, {note.Mood}: {Truncate(note.Text, 90)}");
                }

                // Сравнение частого настроения недели и месяца — модель сама
                // считывает из этого тренд: становится легче или тяжелее.
                string week = DominantMood(notes, 7);
                string month = DominantMood(notes, 30);
                if (week != null && month != null)
                    sb.AppendLine($"- Преобладающее настроение: последняя неделя — {week}, последний месяц — {month}.");

                int days30 = notes
                    .Where(n => n.Timestamp >= now.AddDays(-30))
                    .Select(n => n.Timestamp.ToLocalTime().Date)
                    .Distinct()
                    .Count();
                if (days30 > 0)
                    sb.AppendLine($"- За месяц пользователь вносил записи в {days30} дн. (всего записей: {notes.Count}).");

                int photos = notes.Count(n => n.HasPhoto);
                if (photos > 0)
                    sb.AppendLine($"- В дневнике {photos} записей с фотографиями.");

                var memories = MoodlyDataBase.GetVisyaMemories(8);
                if (memories.Count > 0)
                {
                    sb.AppendLine("- Ты запоминала о пользователе:");
                    foreach (var memory in memories)
                        sb.AppendLine($"  • {memory}");
                }
            }
            catch
            {
                // Контекст — украшение: без него Визи всё равно отвечает.
                return string.Empty;
            }

            return sb.ToString();
        }

        // Настроение, которое чаще всего встречалось за последние days дней.
        private static string? DominantMood(List<Note> notes, int days)
        {
            var window = notes.Where(n => n.Timestamp >= DateTime.Now.AddDays(-days)).ToList();
            if (window.Count == 0) return null;

            var top = window
                .Where(n => !string.IsNullOrWhiteSpace(n.Mood))
                .GroupBy(n => n.Mood)
                .OrderByDescending(g => g.Count())
                .FirstOrDefault();

            return top?.Key;
        }

        // Дата «человеческим» языком: сегодня / вчера / позавчера / N дн. назад.
        private static string RelativeDate(DateTime timestampUtc, DateTime nowLocal)
        {
            DateTime d = timestampUtc.ToLocalTime().Date;
            int days = (nowLocal.Date - d).Days;

            return days switch
            {
                <= 0 => "сегодня",
                1 => "вчера",
                2 => "позавчера",
                < 7 => $"{days} дн. назад",
                < 14 => "неделю назад",
                < 31 => $"{days / 7} нед. назад",
                _ => d.ToString("dd.MM")
            };
        }

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "(без текста)";
            s = s.Replace('\n', ' ').Trim();
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }

        // ---------------- Статус для UI ----------------

        /// <summary>Короткое человекочитаемое состояние для настроек.</summary>
        public static string StatusText()
        {
            return State switch
            {
                EngineState.Ready => Loc.Tr("llm_status_ready"),
                EngineState.Loading => Loc.Tr("llm_status_loading"),
                EngineState.NotAvailable => Loc.Tr("llm_status_notfound"),
                EngineState.InsufficientMemory => Loc.Tr("llm_status_insufficient"),
                EngineState.Failed => Loc.Tr("llm_status_failed"),
                _ => Loc.Tr("llm_status_unknown")
            };
        }
    }
}
