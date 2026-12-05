using System;
using System.Collections.Generic;
using System.Linq;
using Moodly_2V.Services.Localization;

namespace Moodly_2V.Services.Vizya
{
    /// <summary>
    /// Мини-игры для Визи. Состояние — static, приложение — SPA.
    /// </summary>
    public static class VizyaGamesService
    {
        public enum Kind { MoodGuess, TwoTruths, TwentyQuestions }

        private static Kind? _active;
        private static int _round;
        private static int _correct;
        private static int _riddleIndex = -1;

        // Two truths
        private static bool _ttRevealed;
        private static string _ttLastFake = "";

        // Twenty questions
        private static int _tqStep;
        private static bool _tqAnswered;
        private static string _tqLastGuess = "";
        private static string[] _tqCandidates = Array.Empty<string>();

        public static Kind? ActiveKind => _active;
        public static bool IsActive => _active != null;

        // ---------------- Меню и старт ----------------

        public static string Menu()
            => $"{Loc.Tr("game_menu")}\n"
               + $"  {Loc.Tr("game_opt_1")}\n"
               + $"  {Loc.Tr("game_opt_2")}\n"
               + $"  {Loc.Tr("game_opt_3")}";

        public static (string Reply, string Mood) Start(string input)
        {
            string t = input.ToLowerInvariant().Trim();
            Kind kind;

            if (t == "1" || t.Contains("настроени"))
                kind = Kind.MoodGuess;
            else if (t == "2" || t.Contains("правд") || t.Contains("лож"))
                kind = Kind.TwoTruths;
            else if (t == "3" || t.Contains("двадцат") || t.Contains("вопрос"))
                kind = Kind.TwentyQuestions;
            else
                return (Menu(), "play");

            _active = kind;
            _round = 0;
            _correct = 0;
            _riddleIndex = -1;
            _ttRevealed = false;
            _tqStep = 0;
            _tqAnswered = false;
            _tqLastGuess = "";
            _tqCandidates = TqAll.Select(c => c.Emoji).ToArray();

            return kind switch
            {
                Kind.MoodGuess => (NextRiddle(), "joy"),
                Kind.TwoTruths => (Loc.Tr("game_tt_ask"), "play"),
                Kind.TwentyQuestions => (Loc.Tr("game_tq_intro"), "how"),
                _ => (Menu(), "play")
            };
        }

        // ---------------- Обработка ввода ----------------

        public static (string Reply, string Mood)? Handle(string input)
        {
            if (_active == null) return null;

            string t = input.Trim().ToLowerInvariant();

            if (t is "стоп" or "хватит" or "выход" or "закончить" or "закончить игру"
                or "остановить игру" or "не хочу играть" or "stop" or "quit" or "end game"
                or "cancel game" or "i want to stop")
            {
                Stop();
                return (Loc.Tr("game_stop_msg"), "calm");
            }

            return _active switch
            {
                Kind.MoodGuess => MoodGuessReply(input),
                Kind.TwoTruths => TwoTruthsReply(input),
                Kind.TwentyQuestions => TwentyQuestionsReply(input),
                _ => null
            };
        }

        public static void Stop()
        {
            _active = null;
            _round = 0;
            _correct = 0;
            _riddleIndex = -1;
            _ttRevealed = false;
            _ttLastFake = "";
            _tqStep = 0;
            _tqAnswered = false;
            _tqLastGuess = "";
            _tqCandidates = Array.Empty<string>();
        }

        // ==================== Игра 1: Угадай настроение ====================

        private static readonly (string[] Keywords, string Emoji)[] Moods =
        {
            (new[] { "рад", "счастл", "весел", "восторг", "joy", "happy", "вясёлы" }, "😄"),
            (new[] { "устал", "вымот", "сном", "отдых", "tired", "sleep", "цяжка", "стомл" }, "😴"),
            (new[] { "грустн", "плак", "печал", "sad", "грусць", "плач" }, "😢"),
            (new[] { "тревог", "страх", "паник", "scared", "паніка", "трывога", "баюся" }, "😨"),
            (new[] { "люблю", "влюблён", "love", "кахаю", "романти" }, "😍"),
            (new[] { "злюсь", "бешен", "раздраж", "angry", "злы", "злосць" }, "😡")
        };

        private static string NextRiddle()
        {
            _riddleIndex = (_riddleIndex + 1) % Moods.Length;
            return $"{Loc.Tr("game_mood_next")} {Loc.Tr($"game_mood_r{_riddleIndex + 1}")}";
        }

        private static (string Reply, string Mood) MoodGuessReply(string input)
        {
            string t = input.ToLowerInvariant();
            var target = Moods[_riddleIndex];

            foreach (var kw in target.Keywords)
                if (t.Contains(kw))
                {
                    _correct++;
                    _round++;
                    return (
                        $"{Loc.Tr("game_mood_correct")} "
                        + Loc.Tr("game_mood_score")
                              .Replace("{0}", _correct.ToString())
                              .Replace("{1}", _round.ToString())
                        + "\n" + NextRiddle(),
                        "joy");
                }

            return (Loc.Tr("game_mood_wrong"), "think");
        }

        // ==================== Игра 2: Две правды, одна ложь ====================

        private static (string Reply, string Mood)? TwoTruthsReply(string input)
        {
            if (!_ttRevealed)
            {
                var parts = input.Split(',', StringSplitOptions.TrimEntries)
                                 .Where(p => p.Length > 2)
                                 .ToList();

                if (parts.Count < 3)
                    return (Loc.Tr("game_tt_ask"), "play");

                // Самое длинное предложение — вероятная ложь (люди добавляют детали).
                _ttLastFake = parts.OrderByDescending(p => p.Length).First();
                _ttRevealed = true;
                return (Loc.Tr("game_tt_guess").Replace("{0}", _ttLastFake), "play");
            }

            bool confirmYes = IsYes(input);
            Stop();
            return (confirmYes ? Loc.Tr("game_tt_win") : Loc.Tr("game_tt_lose"),
                    confirmYes ? "joy" : "play");
        }

        // ==================== Игра 3: Двадцать вопросов ====================

        // Каждый объект: эмодзи + признаки (живой, больше кошки, домашний, еда, колёса).
        private static readonly (string Emoji, bool Alive, bool BiggerThanCat, bool Indoors, bool IsFood, bool HasWheels)[] TqAll =
        {
            ("🐘", true,  true,  false, false, false),
            ("🐱", true,  false, true,  false, false),
            ("🐶", true,  false, true,  false, false),
            ("🐟", true,  false, false, false, false),
            ("🌳", true,  true,  true,  false, false),
            ("🍎", true,  false, true,  true,  false),
            ("🍕", false, false, true,  true,  false),
            ("🚗", false, true,  true,  false, true),
            ("📱", false, false, true,  false, false)
        };

        // Каждый шаг: вопрос + селектор нужного признака.
        private static readonly (string Key, Func<(string Emoji, bool Alive, bool BiggerThanCat, bool Indoors, bool IsFood, bool HasWheels), bool> Attr)[] TqSteps =
        {
            ("tq_q_alive",   c => c.Alive),
            ("tq_q_bigger",  c => c.BiggerThanCat),
            ("tq_q_home",    c => c.Indoors),
            ("tq_q_food",    c => c.IsFood),
            ("tq_q_wheels",  c => c.HasWheels)
        };

        private static (string Reply, string Mood) TwentyQuestionsReply(string input)
        {
            if (!_tqAnswered)
            {
                bool isYes = IsYes(input);
                var selector = TqSteps[_tqStep].Attr;

                _tqCandidates = _tqCandidates
                    .Where(e => TqAll.First(c => c.Emoji == e) is var c && selector(c) == isYes)
                    .ToArray();

                _tqAnswered = true;

                if (_tqStep >= TqSteps.Length - 1 || _tqCandidates.Length <= 1)
                    return FinalTqGuess();

                _tqStep++;
                return (Loc.Tr(TqSteps[_tqStep].Key), "how");
            }

            bool confirmYes = IsYes(input);
            Stop();
            return (confirmYes ? Loc.Tr("game_tq_win") : Loc.Tr("game_tq_lose"),
                    confirmYes ? "joy" : "play");
        }

        private static (string Reply, string Mood) FinalTqGuess()
        {
            _tqAnswered = false;
            _tqLastGuess = _tqCandidates.Length > 0 ? _tqCandidates[0] : "🤔";
            return (Loc.Tr("game_tq_guess").Replace("{0}", _tqLastGuess), "how");
        }

        private static bool IsYes(string input)
        {
            string t = input.Trim().ToLowerInvariant();
            return t.StartsWith("да") || t.StartsWith("yes") || t.StartsWith("так")
                || t == "ага" || t == "агу" || t == "y" || t == "1";
        }
    }
}
