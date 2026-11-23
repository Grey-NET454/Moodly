using System;
using System.Collections.Generic;
using System.Globalization;
using Moodly_2V.Services.DataBase;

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
            ["bot_reply_default"] = (
                "Слышу. Расскажи чуть подробнее - что для тебя сейчас самое важное в этом?",
                "I hear you. Tell me a bit more - what matters most to you about this right now?",
                "Чую. Апавядзі крыху падрабязней - што для цябе зараз самае важнае ў гэтым?"),

            // Настройки
            ["settings_title"] = ("Настройки", "Settings", "Налады"),
            ["section_profile"] = ("ПРОФИЛЬ", "PROFILE", "ПРОФІЛЬ"),
            ["section_appearance"] = ("ОФОРМЛЕНИЕ", "APPEARANCE", "АФАРМЛЕННЕ"),
            ["section_language"] = ("ЯЗЫК", "LANGUAGE", "МОВА"),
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

            // Приветственный оверлей
            ["tagline"] = ("забота о твоём настроении", "care for your mood", "клопатка пра твой настрой")
        };
    }
}
