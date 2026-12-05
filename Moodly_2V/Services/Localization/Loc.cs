using System;
using System.Collections.Generic;
using System.Globalization;
using Moodly_2V.Services.DataBase;
using Moodly_2V.Services.Mods;

namespace Moodly_2V.Services.Localization
{
    /// <summary>
    /// Локализация приложения. Базовый язык — русский; поддерживаются
    /// белорусский и английский. Строки живут в каталоге ниже, выбор языка
    /// сохраняется в AppSettings (ключ "Language") и применяется мгновенно
    /// через пересборку Shell.
    /// </summary>
    public static class Loc
    {
        // Значение по умолчанию и код базового языка.
        public const string DefaultLanguage = "ru";

        private const string SettingKey = "Language";

        public static string Current { get; private set; } = DefaultLanguage;

        /// <summary>Поднимается после смены языка; UI подписывается, чтобы перестроиться.</summary>
        public static event EventHandler? LanguageChanged;

        // Публичный список языков: код, файл флага из Resources/Languages, нативное название.
        // Для американского английского нужен usa_language.png (файл добавляет пользователь).
        public static readonly (string Code, string Flag, string NativeName)[] Languages =
        {
            ("ru", "russia_language.png", "Русский"),
            ("be", "belarus_language.png", "Беларуская"),
            ("en", "usa_language.png", "English")
        };

        /// <summary>Читает сохранённый язык и применяет культуру. Вызывать до построения UI.</summary>
        public static void Init()
        {
            Current = Normalize(MoodlyDataBase.GetSetting(SettingKey, DefaultLanguage));
            ApplyCulture();
        }

        public static void SetLanguage(string code)
        {
            code = Normalize(code);
            if (code == Current) return;

            Current = code;
            MoodlyDataBase.SetSetting(SettingKey, code);
            ApplyCulture();
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        private static string Normalize(string code)
        {
            // Допускаем как "ru", так и "ru-RU" (старый сид базы).
            var prefix = (code ?? string.Empty).Split('-')[0].Trim().ToLowerInvariant();
            return prefix switch
            {
                "en" => "en",
                "be" => "be",
                _ => "ru"
            };
        }

        private static void ApplyCulture()
        {
            var name = Current switch
            {
                "en" => "en-US",
                "be" => "be-BY",
                _ => "ru-RU"
            };
            try
            {
                var culture = new CultureInfo(name);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
            }
            catch (CultureNotFoundException)
            {
                // Культура недоступна — оставляем прежнюю, переводы это не ломает.
            }
        }

        /// <summary>Перевод строки по ключу; при пропуске — базовый русский, затем сам ключ.</summary>
        public static string Tr(string key)
        {
            string? modText = ModPackageService.GetTextOverride(key, Current);
            if (modText != null) return modText;

            if (!Catalog.TryGetValue(key, out var entry))
                return key;

            return Current switch
            {
                "en" => entry.En,
                "be" => entry.Be,
                _ => entry.Ru
            };
        }

        /// <summary>Перевод с подстановкой, напр. TrFormat("hello_user", имя).</summary>
        public static string TrFormat(string key, params object[] args)
            => string.Format(Tr(key), args);

        /// <summary>Форма слова «запись» для числа записей с учётом языка.</summary>
        public static string EntriesWord(int count)
        {
            if (Current == "en")
                return count == 1 ? "entry" : "entries";

            int mod10 = count % 10, mod100 = count % 100;
            if (mod10 == 1 && mod100 != 11) return Tr("entry_one");
            if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return Tr("entry_few");
            return Tr("entry_many");
        }

        // ---------------- Каталог ----------------
        // Ключ -> (русский, английский, белорусский). Русский — базовый.

        private static readonly Dictionary<string, (string Ru, string En, string Be)> Catalog = new()
        {
            // Общие
            ["ok"] = ("ОК", "OK", "OK"),
            ["cancel"] = ("Отмена", "Cancel", "Адмена"),
            ["save"] = ("Сохранить", "Save", "Захаваць"),
            ["clear"] = ("Очистить", "Clear", "Ачысціць"),
            ["delete"] = ("Удалить", "Delete", "Выдаліць"),
            ["error"] = ("Ошибка", "Error", "Памылка"),
            ["hello"] = ("Привет", "Hello", "Прывітанне"),
            ["ask_name"] = ("Как тебя зовут?", "What is your name?", "Як цябе завуць?"),

            // Приветствие / главная
            ["greet_night"] = ("Доброй ночи", "Good night", "Добрай ночы"),
            ["greet_morning"] = ("Доброе утро", "Good morning", "Добрай раніцы"),
            ["greet_day"] = ("Добрый день", "Good afternoon", "Добры дзень"),
            ["greet_evening"] = ("Добрый вечер", "Good evening", "Добры вечар"),
            ["how_are_you_today"] = ("Как ты сегодня?", "How are you today?", "Як ты сёння?"),
            ["what_happened"] = ("Что сегодня произошло?", "What happened today?", "Шо адбылося сёння?"),
            ["add_photo"] = ("+ Добавить фото", "+ Add photo", "+ Дадаць фота"),
            ["replace_photo"] = ("Заменить фото", "Replace photo", "Замяніць фота"),
            ["choose_photo"] = ("Выберите фото", "Choose a photo", "Абярыце фота"),
            ["photo_pick_failed"] = ("Не удалось выбрать фото.", "Could not pick a photo.", "Не атрымалася выбраць фота."),
            ["last_entry"] = ("Последняя запись", "Last entry", "Апошні запіс"),
            ["entry_no_text"] = ("Запись без текста", "Entry without text", "Запіс без тэксту"),
            ["mood_needed_title"] = ("Нужно настроение", "Pick a mood", "Трэба настрой"),
            ["mood_needed_text"] = (
                "Сначала выбери смайлик - без него запись не сохраняется.",
                "Choose an emoji first - the entry won't save without it.",
                "Спачатку абяры смайлік - без яго запіс не захоўваецца."),
            ["got_it"] = ("Понятно", "Got it", "Зразумела"),

            // История
            ["entries_title"] = ("История", "History", "Гісторыя"),
            ["entries_empty_title"] = ("Записей пока нет", "No entries yet", "Запісаў пакуль няма"),
            ["entries_empty_hint"] = ("Добавь первое настроение на главной", "Add your first mood on the home screen", "Дадай першы настрой на галоўнай"),
            ["entries_empty_word"] = ("пока пусто", "empty for now", "пакуль пуста"),
            ["entry_one"] = ("запись", "entry", "запіс"),
            ["entry_few"] = ("записи", "entries", "запісы"),
            ["entry_many"] = ("записей", "entries", "запісаў"),
            ["delete_entry_title"] = ("Удалить запись?", "Delete this entry?", "Выдаліць запіс?"),
            ["self_initial"] = ("Я", "Me", "Я"),

            // Бот
            ["bot_title"] = ("Бот", "Bot", "Бот"),
            ["bot_name"] = ("Визя", "Visya", "Візя"),
            ["bot_online"] = ("на связи", "online", "на сувязі"),
            ["bot_input_placeholder"] = ("Напиши, как у тебя дела", "Tell me how you're doing", "Напішы, як у цябе справы"),
            ["bot_send"] = ("Отправить", "Send", "Адправіць"),
            ["bot_greeting"] = (
                "Привет! Я Визя. Расскажи, как прошёл твой день - что было приятно, а что задело?",
                "Hi! I'm Visya. Tell me how your day went - what felt good, and what bothered you?",
                "Прывітанне! Я Візя. Апавядзі, як прайшоў твой дзень - што было прыемна, а што зачапіла?"),
            ["bot_reply_tired"] = (
                "Похоже, сил почти не осталось. Что сегодня можно упростить или перенести?",
                "Sounds like you're almost out of energy. What could be simplified or postponed today?",
                "Падобна, сіл амаль не засталося. Што сёння можна спрасціць або перанесці?"),
            ["bot_reply_anxious"] = (
                "Попробуй замедлиться: три спокойных вдоха и три вещи, которые ты можешь контролировать прямо сейчас.",
                "Try to slow down: three calm breaths and three things you can control right now.",
                "Паспрабуй запаволіцца: тры спакойныя ўдыхі і тры рэчы, якія ты можаш кантраляваць проста зараз."),
            ["bot_reply_sad"] = (
                "Жаль, что так. Что именно произошло и что ты почувствовал? Подробная запись помогает это разобрать.",
                "I'm sorry it's like that. What exactly happened and how did you feel? A detailed entry helps sort it out.",
                "Шкада, што так. Што менавіта адбылося і што ты адчуў? Падрабязны запіс дапамагае разабрацца."),
            ["bot_reply_happy"] = (
                "Здорово! Зацепи деталь: что именно это сделало приятным? Такие заметки выручают в плохие дни.",
                "Great! Pin the detail: what exactly made it pleasant? Such notes help on bad days.",
                "Выдатна! Чапляй дэталь: што менавіта зрабіла гэта прыемным? Такія нататкі ратууюць у дрэнныя дні."),
            ["bot_reply_overload"] = (
                "Похоже на перегруз. Отметь сегодня настроение и одну вещь, которую точно можно отложить.",
                "Looks like an overload. Log your mood today and one thing you can definitely put off.",
                "Падобна на перагруз. Адзнач сёння настрой і адну справу, якую дакладна можна адкласці."),
            ["bot_reply_hello"] = (
                "Привет! Я рядом. А как ты?",
                "Hey! I'm here. And how are you?",
                "Прывітанне! Я побач. А як ты?"),
            ["bot_reply_hello2"] = (
                "Приветик! Рада тебя видеть. Что сегодня на душе?",
                "Hey there! Good to see you. What's on your mind today?",
                "Прывітанне! Рада цябе бачыць. Што сёння на душы?"),
            ["bot_reply_default"] = (
                "Слышу. Расскажи чуть подробнее - что для тебя сейчас самое важное в этом?",
                "I hear you. Tell me a bit more - what matters most to you about this right now?",
                "Чую. Апавядзі крыху падрабязней - што для цябе зараз самае важнае ў гэтым?"),
            ["bot_reply_default2"] = (
                "Понимаю. Как давно ты так себя чувствуешь?",
                "I see. How long have you been feeling this way?",
                "Разумею. Даўно ты так сябе адчуваеш?"),
            ["bot_reply_default3"] = (
                "Интересно. Давай разложим это по полочкам вместе - с чего начнём?",
                "Interesting. Let's sort it out together - where do we start?",
                "Цікава. Давай разложым гэта па паліцах разам - з чаго пачнем?"),
            ["bot_reply_tired2"] = (
                "Знакомо. Разреши себе сегодня одно маленькое «нет» и отложи одну задачу.",
                "Familiar. Allow yourself one small 'no' today and put one task aside.",
                "Знаёма. Дазволь сабе сёння адно маленькае «не» і адкладзі адну справу."),
            ["bot_reply_anxious2"] = (
                "Давай заземлимся: назови пять вещей, которые ты видишь прямо сейчас.",
                "Let's ground yourself: name five things you can see right now.",
                "Давай зямлімся: назаві пяць рэчаў, якія ты бачыш проста зараз."),
            ["bot_reply_sad2"] = (
                "Мне жаль, что так вышло. Что задело сильнее всего - я выслушаю.",
                "I'm sorry it happened. What hurt the most - I'm listening.",
                "Мне шкада, што так выйшла. Што зачапіла мацней за ўсё - я выслухаю."),
            ["bot_reply_happy2"] = (
                "Как здорово! Сохрани это ощущение в запись - пригодится в трудный день.",
                "That's wonderful! Save this feeling in an entry - it helps on a hard day.",
                "Як выдатна! Захавай гэта адчуванне ў запіс - спатрэбіцца ў цяжкі дзень."),
            ["bot_reply_overload2"] = (
                "На тебя свалилось слишком много. Выпиши три дела и оставь пока только одно.",
                "Too much landed on you. Write down three tasks and keep only one for now.",
                "На цябе звалілася занадта шмат. выпіши тры справы і пакінь пакуль адну."),
            ["bot_reply_help"] = (
                "Я слушаю. Могу выслушать, помочь разобрать день, вспомнить твои записи и поиграть. С чего начнём?",
                "I'm listening. I can hear you out, help sort the day, recall your entries and play. Where shall we start?",
                "Я чую. Магу выслухаць, дапамагчы разабраць дзень, успомніць твае запісы і пагуляць. З чаго пачнем?"),
            ["bot_reply_capabilities"] = (
                "Умею обсуждать настроение, искать причины, напоминать записи дневника и играть в «угадай настроение», «две правды, одна ложь» и «двадцать вопросов». Напиши «поиграем».",
                "I can talk about moods, look for reasons, recall diary entries and play 'guess the mood', 'two truths and a lie' and 'twenty questions'. Type 'let's play'.",
                "Умею абмяркоўваць настрой, шукаць прычыны, нагадваць запісы дзённіка і гуляць у «адгадай настрой», «дзве праўды, адна ілжа» і «дваццаць пытанняў». Напішы «пагуляем»."),
            ["bot_reply_about"] = (
                "Я Визя - твой компаньон в Moodly. Я не заменяю психолога, но всегда рядом, когда хочется поговорить.",
                "I'm Visya - your companion in Moodly. I don't replace a psychologist, but I'm always here when you want to talk.",
                "Я Візя - твой кампаньён у Moodly. Я не замяняю псіхолага, але заўсёды побач, калі хочацца пагаварыць."),
            ["bot_reply_thanks"] = (
                "Всегда пожалуйста. Я рядом, если захочешь продолжить.",
                "Anytime. I'm here if you want to continue.",
                "Заўсёды калі ласка. Я побач, калі захочаш працягнуць."),
            ["bot_reply_bored"] = (
                "Скучно? У меня есть три мини-игры. Напиши «поиграем» - и выберем одну.",
                "Bored? I have three mini-games. Type 'let's play' and we'll pick one.",
                "Нудна? У мяне ёсць тры міні-гульні. Напішы «пагуляем» - і абярэм адну."),

            // Настройки
            ["settings_title"] = ("Настройки", "Settings", "Налады"),
            ["section_profile"] = ("ПРОФИЛЬ", "PROFILE", "ПРОФІЛЬ"),
            ["avatar_choose"] = ("Выбрать фото", "Choose photo", "Выбраць фота"),
            ["avatar_remove"] = ("Удалить фото", "Remove photo", "Выдаліць фота"),
            ["avatar_hint"] = ("Фото будет храниться только на этом устройстве (PNG или JPEG, до 5 МБ).", "Your photo stays on this device (PNG or JPEG, up to 5 MB).", "Фота будзе захоўвацца толькі на гэтай прыладзе (PNG або JPEG, да 5 МБ)."),
            ["avatar_pick_title"] = ("Выберите фото профиля", "Choose a profile photo", "Абярыце фота профілю"),
            ["avatar_invalid"] = ("Не удалось установить фото. Выберите изображение PNG или JPEG размером не более 5 МБ. Подробности: {0}", "Could not set the photo. Choose a PNG or JPEG image up to 5 MB. Details: {0}", "Не атрымалася ўсталяваць фота. Абярыце выяву PNG або JPEG памерам да 5 МБ. Падрабязнасці: {0}"),
            ["section_appearance"] = ("ОФОРМЛЕНИЕ", "APPEARANCE", "АФАРМЛЕННЕ"),
            ["section_language"] = ("ЯЗЫК", "LANGUAGE", "МОВА"),
            ["section_chat"] = ("ЧАТ ВИЗИ", "VIZYA CHAT", "ЧАТ ВІЗІ"),
            ["mods_section"] = ("МОДЫ И ДОПОЛНЕНИЯ", "MODS AND ADD-ONS", "МОДЫ І ДАДАТКІ"),
            ["mod_feature_themes"] = ("темы", "themes", "тэмы"),
            ["mod_feature_sprites"] = ("спрайты", "sprites", "спрайты"),
            ["mod_feature_texts"] = ("тексты", "texts", "тэксты"),
            ["mod_feature_minigames"] = ("мини-игры", "mini-games", "міні-гульні"),
            ["mod_add"] = ("Добавить мод", "Add a mod", "Дадаць мод"),
            ["mods_hint"] = ("Устанавливайте только пакеты .moodlymod с темами, текстами, изображениями и данными мини-игр. Исполняемый код не поддерживается.", "Install .moodlymod packages containing themes, text, images and mini-game data. Executable code is not supported.", "Усталёўвайце толькі пакеты .moodlymod з тэмамі, тэкстамі, выявамі і данымі міні-гульняў. Выканальны код не падтрымліваецца."),
            ["mods_empty"] = ("Установленных модов пока нет.", "No mods installed yet.", "Пакуль няма ўсталяваных модаў."),
            ["mod_picker_title"] = ("Выберите пакет .moodlymod", "Choose a .moodlymod package", "Выберыце пакет .moodlymod"),
            ["mod_installed"] = ("Мод «{0}» установлен.", "Mod “{0}” installed.", "Мод «{0}» усталяваны."),
            ["mod_install_failed"] = ("Не удалось установить пакет: {0}", "Could not install package: {0}", "Не атрымалася ўсталяваць пакет: {0}"),
            ["mod_remove"] = ("Удалить", "Remove", "Выдаліць"),
            ["mod_remove_title"] = ("Удалить мод?", "Remove mod?", "Выдаліць мод?"),
            ["mod_remove_text"] = ("Мод «{0}» и его файлы будут удалены.", "Mod “{0}” and its files will be removed.", "Мод «{0}» і яго файлы будуць выдалены."),
            ["clear_chat"] = ("Очистить чат", "Clear chat", "Ачысціць чат"),
            ["chat_hint"] = ("Сбросить переписку и начать новый диалог с Визей.", "Erase the conversation and start a new one with Vizya.", "Скінуць перапіску і пачаць новую размову з Візяй."),
            ["clear_chat_title"] = ("Очистить чат?", "Clear chat?", "Ачысціць чат?"),
            ["clear_chat_text"] = ("Вся переписка с Визей будет удалена без возможности восстановления.", "The entire conversation with Vizya will be permanently deleted.", "Уся перапіска з Візяй будзе выдалена без магчымасці аднаўлення."),
            ["chat_cleared"] = ("Чат очищен. Можно начать новый разговор.", "Chat cleared. You can start a new conversation.", "Чат ачышчаны. Можна пачаць новую размову."),
            ["section_data"] = ("ДАННЫЕ", "DATA", "ДАДЗЕНЫЯ"),
            ["name_cleared"] = ("Имя удалено.", "Name removed.", "Імя выдалена."),
            ["dark_theme"] = ("Тёмная тема", "Dark theme", "Цёмная тэма"),
            ["dark_theme_hint"] = ("Оформление меняется сразу", "The look changes right away", "Афармленне мяняецца адразу"),
            ["background_music"] = ("Фоновая музыка", "Background music", "Фонавая музыка"),
            ["background_music_hint"] = ("Треки играют по кругу", "Tracks play on a loop", "Трэкі гуляюць па коле"),
            ["animations"] = ("Анимации", "Animations", "Анімацыі"),
            ["animations_hint"] = ("Плавные переходы и покачивание", "Smooth transitions and sway", "Плаўныя пераходы і пахістванне"),
            ["language_hint"] = ("Язык меняется сразу во всём приложении", "The language switches across the whole app right away", "Мова мяняецца адразу ва ўсёй праграме"),
            ["data_hint"] = ("Записи хранятся только на этом устройстве.", "Entries are stored on this device only.", "Запісы захоўваюцца толькі на гэтай прыладзе."),
            ["exit_app"] = ("Выйти из приложения", "Exit the app", "Выйсці з праграмы"),
            ["delete_all_entries"] = ("Удалить все записи", "Delete all entries", "Выдаліць усе запісы"),
            ["clear_history_title"] = ("Очистить историю?", "Clear the history?", "Ачысціць гісторыю?"),
            ["clear_history_text"] = (
                "Все записи будут удалены без возможности восстановления.",
                "All entries will be deleted beyond recovery.",
                "Усе запісы будуць выдалены без магчымасці аднаўлення."),
            ["history_cleared"] = ("История очищена.", "History cleared.", "Гісторыя ачышчана."),
            ["done"] = ("Готово", "Done", "Гатова"),
            ["empty_name_title"] = ("Пустое имя", "Empty name", "Пустае імя"),
            ["empty_name_text"] = (
                "Введи имя - оно появится в приветствии на главной.",
                "Enter a name - it will appear in the greeting on the home screen.",
                "Увядзі імя - яно з'явіцца ў прывітанні на галоўнай."),
            ["saved_title"] = ("Сохранено", "Saved", "Захавана"),
            ["hello_user"] = ("Привет, {0}!", "Hello, {0}!", "Прывітанне, {0}!"),

            // Поддержка автора
            ["section_support"] = ("ПОДДЕРЖКА", "SUPPORT", "ПАТРЫМКА"),
            ["donate_button"] = ("☕ Поддержать автора", "☕ Support the author", "☕ Падтрымаць аўтара"),
            ["donate_hint"] = (
                "Приложение бесплатное и без рекламы - ваша поддержка помогает развивать Moodly.",
                "The app is free and ad-free - your support helps Moodly grow.",
                "Праграма бясплатная і без рэкламы - ваша падтрымка дапамагае развіваць Moodly."),
            ["donate_fallback"] = (
                "Не удалось открыть браузер. Ссылка скопирована - вставьте её в адресную строку.",
                "Could not open the browser. The link was copied - paste it into the address bar.",
                "Не атрымалася адкрыць браўзер. Спасылка скапіявана - устаўце яе ў адрасны радок."),

            // Статистика
            ["stats_title"] = ("Статистика", "Statistics", "Статыстыка"),
            ["calendar_title"] = ("Календарь настроения", "Mood calendar", "Каляндар настрою"),
            ["distribution_title"] = ("Распределение настроений", "Mood distribution", "Размеркаванне настрою"),
            ["trend_title"] = ("Средний настрой (14 дней)", "Average mood (14 days)", "Сярэдні настрой (14 дзён)"),
            ["summary_total"] = ("Всего записей", "Total entries", "Усяго запісаў"),
            ["summary_days"] = ("Дней с записями", "Days tracked", "Дзён з запісамі"),
            ["summary_best"] = ("Частый настрой", "Top mood", "Часты настрой"),
            ["no_stats_data"] = ("Записей пока нет — добавь первое настроение", "No entries yet - add your first mood", "Запісаў пакуль няма - дадай першы настрой"),

            // Дни недели (понедельник = 1)
            ["wd_1"] = ("Пн", "Mo", "Пн"),
            ["wd_2"] = ("Вт", "Tu", "Аў"),
            ["wd_3"] = ("Ср", "We", "Ср"),
            ["wd_4"] = ("Чт", "Th", "Чц"),
            ["wd_5"] = ("Пт", "Fr", "Пт"),
            ["wd_6"] = ("Сб", "Sa", "Сб"),
            ["wd_7"] = ("Вс", "Su", "Нд"),

            // Месяцы
            ["month_1"] = ("Январь", "January", "Студзень"),
            ["month_2"] = ("Февраль", "February", "Люты"),
            ["month_3"] = ("Март", "March", "Сакавік"),
            ["month_4"] = ("Апрель", "April", "Красавік"),
            ["month_5"] = ("Май", "May", "Травень"),
            ["month_6"] = ("Июнь", "June", "Чэрвень"),
            ["month_7"] = ("Июль", "July", "Ліпень"),
            ["month_8"] = ("Август", "August", "Жнівень"),
            ["month_9"] = ("Сентябрь", "September", "Верасень"),
            ["month_10"] = ("Октябрь", "October", "Кастрычнік"),
            ["month_11"] = ("Ноябрь", "November", "Лістапад"),
            ["month_12"] = ("Декабрь", "December", "Снежань"),

            // Мини-игры
            ["game_title"] = ("МИНИ-ИГРЫ", "GAMES", "ГУЛЬНІ"),
            ["game_menu"] = (
                "Что поиграем?",
                "What shall we play?",
                "Што пагуляем?"),
            ["game_opt_1"] = ("Угадай настроение", "Guess the mood", "Адгадай настрой"),
            ["game_opt_2"] = ("Две правды, одна ложь", "Two truths, a lie", "Дзве праўды, адна ілжа"),
            ["game_opt_3"] = ("Двадцать вопросов", "Twenty questions", "Дваццаць пытанняў"),
            ["game_decline"] = ("Не сейчас", "Not now", "Не зараз"),
            ["game_declined"] = ("Хорошо, поиграем в другой раз!", "All right, maybe another time!", "Добра, пагуляем іншым разам!"),
            ["game_quit"] = ("Завершить игру", "End game", "Завяршыць гульню"),
            ["mod_game_correct"] = ("Верно! Отлично справился! 🎉", "That's right! Well done! 🎉", "Правільна! Выдатна атрымалася! 🎉"),
            ["mod_game_wrong"] = ("Не совсем. Попробуй ещё раз или нажми «Завершить игру».", "Not quite. Try again or press “End game”.", "Не зусім. Паспрабуй яшчэ або націсні «Завяршыць гульню»."),
            ["game_stop"] = ("стоп", "stop", "стоп"),
            ["game_stop_msg"] = ("Игра завершена.", "Game over.", "Гульня скончаная."),
            ["game_mood_r1"] = ("Я радуюсь, когда солнце светит, а ты — когда? 😊", "I smile at sunshine, when do you? 😊", "Я рада, калі свеціць сонца, а ты — калі? 😊"),
            ["game_mood_r2"] = ("Хочется свернуться калачиком под одеялом с горячим чаем… ☕", "Wanna curl up under a blanket with hot tea… ☕", "Хочацца свернуцца калячыкам пад дэялкам з гарачым чаям… ☕"),
            ["game_mood_r3"] = ("Просыпаюсь, а глаза ещё закрыты — хочется ещё поспать 😴", "Woke up but eyes are still shut — wanna sleep more 😴", "Прабуджаюся, а вочы яшчэ закрыты — хочацца яшчэ па спачы 😴"),
            ["game_mood_r4"] = ("Сердце стучит, ладони мокрые, всё идёт не по плану… 💓", "Heart pounding, palms sweaty, everything going wrong… 💓", "Сэрца стукае, далоні мокрыя, усё ідзе не па плане… 💓"),
            ["game_mood_r5"] = ("Только что увидел(а) что-то невероятно красивое! 🌅", "Just saw something incredibly beautiful! 🌅", "Менавіта бачыла нешта неверагодна прыгожае! 🌅"),
            ["game_mood_r6"] = ("Опять опоздала на автобус, дождь, телефон разрядился… 😩", "Missed the bus again, rain, phone died… 😩", "Зноў спазнілася на аўтобус, дождж, тэлефон разрадзіўся… 😩"),
            ["game_mood_correct"] = ("Точно! 🎉", "Right on! 🎉", "Менавіта! 🎉"),
            ["game_mood_wrong"] = ("Почти! Попробуй ещё раз.", "Close! Try again.", "Паняць! Яшчэ паспрабуй."),
            ["game_mood_score"] = ("Счёт: {0} из {1}", "Score: {0} of {1}", "Лік: {0} з {1}"),
            ["game_mood_next"] = ("Следующее:", "Next:", "Наступнае:"),
            ["game_tt_ask"] = (
                "Напиши три факта о себе: два настоящих, один вымышленный.",
                "Write three facts about yourself: two true, one fake.",
                "Напішы тры факты пра сябе: два сапраўдныя, адзін выдуманы."),
            ["game_tt_guess"] = (
                "Хм… похожу, выдумка — \"{0}\". Я права?",
                "Hmm… I guess \"{0}\" is fake. Am I right?",
                "Хм… падобна, што ілжа — \"{0}\". Я правая?"),
            ["game_tt_win"] = ("Значит, я попала! 🎯", "I got it! 🎯", "Значыць, я трапіла! 🎯"),
            ["game_tt_lose"] = ("Ха, ты меня обманул! Я не угадала.", "Haha, you got me! I missed.", "Ха, ты мяне абмануў! Я не адгадала."),
            ["game_tq_intro"] = (
                "Загадай что-нибудь — животное, предмет или еду. Я задам до 5 вопросов.",
                "Think of something — animal, object, or food. I'll ask up to 5 questions.",
                "Загадай нешта — жывёла, прадмет або ежа. Я задам да 5 пытанняў."),
            ["game_tq_guess"] = ("Мой ответ: {0}. Угадала?", "My guess: {0}. Got it?", "Мой адказ: {0}. Адгадала?"),
            ["game_tq_win"] = ("Я знала! 🥳", "I knew it! 🥳", "Я ведала! 🥳"),
            ["game_tq_lose"] = ("Хитрый! Может, на следующем раунде я справлюсь.", "Sly one! Maybe next round.", "Хітрык! Можа, наступным разам справлюся."),
            ["tq_q_alive"] = ("Это живое?", "Is it alive?", "Гэта жывое?"),
            ["tq_q_bigger"] = ("Это больше кошки?", "Is it bigger than a cat?", "Гэта больш за кошкі?"),
            ["tq_q_home"] = ("Это можно найти дома?", "Can you find it at home?", "Ці можна знайсці гэта дома?"),
            ["tq_q_food"] = ("Это еда?", "Is it food?", "Гэта ежа?"),
            ["tq_q_wheels"] = ("У этого есть колёса?", "Does it have wheels?", "Ці ёсць у гэта колы?"),
            ["game_yes_no_only"] = ("Ответь, пожалуйста, «да» или «нет».", "Please answer with 'yes' or 'no'.", "Адказь, калі ласка, «так» ці «не»."),
            ["game_none"] = ("Сейчас активна другая игра.", "Another game is active.", "Зараз актыўная іншая гульня."),

            // Локальная нейросеть
            ["section_llm"] = ("НЕЙРОСЕТЬ", "NEURAL NETWORK", "НЕЙРАСЕЦЬ"),
            ["llm_enabled"] = ("Локальная нейросеть", "Local neural network", "Лакальная нейрасеть"),
            ["llm_hint"] = ("Визя думает сама, без интернета — модель загружается при первом сообщении.", "Visya thinks locally, no internet needed — loads on first message.", "Візязь думае сама, без інтэрнэту — мадэль загружаецца пры першым паведамленні."),
            ["llm_status_ready"] = ("Загружена", "Loaded", "Загружана"),
            ["llm_status_notfound"] = ("Модель не найдена", "Model not found", "Мадэль не знойдзена"),
            ["llm_status_loading"] = ("Загрузка…", "Loading…", "Загрузка…"),
            ["llm_status_failed"] = ("Ошибка загрузки", "Load error", "Памылка загружання"),
            ["llm_status_insufficient"] = ("Не хватает памяти (нужно 5 ГБ+)", "Not enough RAM (5 GB+ needed)", "Не хапае памяці (трэба 5 ГБ+)"),
            ["llm_status_off"] = ("Отключена", "Disabled", "Адключана"),
            ["llm_status_unknown"] = ("Не проверялась", "Not checked", "Не правяровалася"),
            ["llm_waking"] = ("Визя просыпается… загружаю модель.", "Visya is waking up… loading the model.", "Візязь прабуджаецца… загружаю мадэль."),            ["llm_not_found_dialog"] = (
                "Файл .litertlm не найден в стандартных папках. Укажите путь к модели вручную в настройках или положите её в {0}.",
                ".litertlm file not found in default folders. Specify the model path in settings or place it in {0}.",
                "Файл .litertlm не знойдзены ў стандартных папках. Пакажце шлях да мадэлі ў наладах або пакладзіце яе ў {0}."),
            ["llm_oom_dialog"] = (
                "Для этой модели не хватает оперативной памяти. Нужно минимум 5 ГБ свободной RAM — попробуйте модель поменьше (например, E2B вместо E4B) или закройте другие программы.",
                "Not enough RAM for this model. At least 5 GB of free RAM is needed — try a smaller model (e.g. E2B instead of E4B) or close other apps.",
                "Для гэтай мадэлі не хапае аператыўнай памяці. Трэба мінімум 5 ГБ свабоднай RAM — паспрабуйце мадэль менш (напрыклад, E2B замест E4B) або зачыніце іншыя праграмы."),

            // Приветственный оверлей
            ["tagline"] = ("забота о твоём настроении", "care for your mood", "клопатка пра твой настрой")
        };
    }
}
