using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Moodly_2V.Models;
using Moodly_2V.Services;
using Moodly_2V.Services.Localization;

namespace Moodly_2V.Pages
{
    /// <summary>
    /// Статистика настроения по записям пользователя: календарь месяца,
    /// распределение эмоций и тренд среднего настроения за 14 дней.
    /// Все данные берутся из таблицы MoodEntries через StorageService.
    /// </summary>
    public class StatsPage : ContentPage
    {
        // Эмодзи -> числовое значение настроения (от лучшего к худшему) и цвет диаграмм.
        private static readonly (string Emoji, int Value, Color Fill)[] MoodScale =
        {
            ("😄", 8, Color.FromArgb("#F9C22E")),
            ("😁", 7, Color.FromArgb("#7ED957")),
            ("🙂", 6, Color.FromArgb("#4FC3F7")),
            ("😐", 5, Color.FromArgb("#9AA5B1")),
            ("😕", 4, Color.FromArgb("#F59F5C")),
            ("😔", 3, Color.FromArgb("#B39DDB")),
            ("😢", 2, Color.FromArgb("#5C8DF6")),
            ("😴", 1, Color.FromArgb("#7986CB"))
        };

        private const double TrackWidth = 200;

        private readonly Label _monthLabel;
        private readonly Grid _calendarGrid;
        private readonly Grid _summaryGrid;
        private readonly VerticalStackLayout _distributionPanel;
        private readonly VerticalStackLayout _trendPanel;
        private readonly Label _emptyHint;

        private readonly Border _calendarCard;
        private readonly Border _summaryCard;
        private readonly Border _distributionCard;
        private readonly Border _trendCard;
        private readonly Grid _header;

        private readonly DateTime _today = DateTime.Now.Date;
        private DateTime _month;

        private List<Note> _notes = new();
        private bool _entrancePlayed;

        public StatsPage()
        {
            Title = Loc.Tr("stats_title");
            // Pages pushed via GoToAsync show Shell's own back button ("← Moodly")
            // by default. Hiding the nav bar alone is not enough on Windows: the
            // back button is drawn in the title bar area, so hide it explicitly.
            // The page carries its own back button.
            Shell.SetNavBarIsVisible(this, false);
            Shell.SetBackButtonBehavior(this, new BackButtonBehavior
            {
                IsVisible = false,
                IsEnabled = false
            });
            Theme.ApplyPage(this);
            _month = new DateTime(_today.Year, _today.Month, 1);

            // ---- Header: back + title ----
            var backBtn = Theme.GhostButton("←");
            backBtn.FontSize = 16;
            backBtn.Clicked += async (_, _) =>
            {
                AudioService.PlayClick();
                await Shell.Current.GoToAsync("..");
            };

            var title = new Label
            {
                Text = Loc.Tr("stats_title"),
                FontSize = 24,
                FontAttributes = FontAttributes.Bold,
                VerticalTextAlignment = TextAlignment.Center
            };

            _header = new Grid { ColumnSpacing = 10 };
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            _header.Add(backBtn, 0, 0);
            _header.Add(title, 1, 0);

            // ---- Calendar ----
            var prevBtn = Theme.GhostButton("‹");
            prevBtn.Clicked += (_, _) => { AudioService.PlayClick(); _month = _month.AddMonths(-1); RebuildCalendar(); };
            var nextBtn = Theme.GhostButton("›");
            nextBtn.Clicked += (_, _) => { AudioService.PlayClick(); _month = _month.AddMonths(1); RebuildCalendar(); };

            _monthLabel = new Label
            {
                FontSize = 16,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };

            var monthRow = new Grid();
            monthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            monthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            monthRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            monthRow.Add(prevBtn, 0, 0);
            monthRow.Add(_monthLabel, 1, 0);
            monthRow.Add(nextBtn, 2, 0);

            var weekHeader = new Grid();
            for (int i = 0; i < 7; i++)
            {
                weekHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                var dayLabel = Theme.Muted(Loc.Tr($"wd_{i + 1}"), 11);
                dayLabel.HorizontalTextAlignment = TextAlignment.Center;
                weekHeader.Add(dayLabel, i, 0);
            }

            _calendarGrid = new Grid { RowSpacing = 2 };
            for (int i = 0; i < 7; i++)
                _calendarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

            var calendarBody = new VerticalStackLayout { Spacing = 10 };
            calendarBody.Children.Add(Theme.SectionTitle(Loc.Tr("calendar_title")));
            calendarBody.Children.Add(monthRow);
            calendarBody.Children.Add(weekHeader);
            calendarBody.Children.Add(_calendarGrid);
            _calendarCard = Theme.Card(calendarBody);

            // ---- Summary ----
            _summaryGrid = new Grid { ColumnSpacing = 10 };
            for (int i = 0; i < 3; i++)
                _summaryGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            _summaryCard = Theme.Card(_summaryGrid);

            // ---- Distribution ----
            _distributionPanel = new VerticalStackLayout { Spacing = 8 };
            var distributionBody = new VerticalStackLayout { Spacing = 10 };
            distributionBody.Children.Add(Theme.SectionTitle(Loc.Tr("distribution_title")));
            distributionBody.Children.Add(_distributionPanel);
            _distributionCard = Theme.Card(distributionBody);

            // ---- Trend ----
            _trendPanel = new VerticalStackLayout { Spacing = 6 };
            var trendBody = new VerticalStackLayout { Spacing = 10 };
            trendBody.Children.Add(Theme.SectionTitle(Loc.Tr("trend_title")));
            trendBody.Children.Add(_trendPanel);
            _trendCard = Theme.Card(trendBody);

            _emptyHint = Theme.Muted(Loc.Tr("no_stats_data"), 14);
            _emptyHint.HorizontalTextAlignment = TextAlignment.Center;
            _emptyHint.IsVisible = false;

            var responsiveGrid = new Grid
            {
                Padding = new Thickness(20, 16, 20, 126),
                ColumnSpacing = 14,
                RowSpacing = 14,
                HorizontalOptions = LayoutOptions.Center,
                MaximumWidthRequest = 1100
            };
            void ArrangeStats(double width)
            {
                bool wide = width >= 760;
                if (responsiveGrid.ColumnDefinitions.Count == (wide ? 2 : 1)) return;

                responsiveGrid.Children.Clear();
                responsiveGrid.RowDefinitions.Clear();
                responsiveGrid.ColumnDefinitions.Clear();
                responsiveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                if (wide)
                    responsiveGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

                responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                responsiveGrid.Add(_header, 0, 0);
                Grid.SetColumnSpan(_header, wide ? 2 : 1);
                responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                responsiveGrid.Add(_calendarCard, 0, 1);
                if (wide)
                {
                    responsiveGrid.Add(_summaryCard, 1, 1);
                    responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    responsiveGrid.Add(_emptyHint, 0, 2);
                    Grid.SetColumnSpan(_emptyHint, 2);
                    responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    responsiveGrid.Add(_distributionCard, 0, 3);
                    responsiveGrid.Add(_trendCard, 1, 3);
                }
                else
                {
                    responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    responsiveGrid.Add(_emptyHint, 0, 2);
                    responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    responsiveGrid.Add(_summaryCard, 0, 3);
                    responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    responsiveGrid.Add(_distributionCard, 0, 4);
                    responsiveGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    responsiveGrid.Add(_trendCard, 0, 5);
                }
            }
            responsiveGrid.SizeChanged += (_, _) => ArrangeStats(responsiveGrid.Width);
            ArrangeStats(0);

            var scroll = new ScrollView { Content = responsiveGrid };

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

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            _notes = await StorageService.LoadNotesAsync();
            RebuildAll();

            if (_entrancePlayed) return;
            _entrancePlayed = true;
            Motion.EnterCascade(new VisualElement[]
            {
                _header, _calendarCard, _summaryCard, _distributionCard, _trendCard
            });
        }

        private void RebuildAll()
        {
            bool hasData = _notes.Count > 0;
            _emptyHint.IsVisible = !hasData;
            _summaryCard.IsVisible = hasData;
            _distributionCard.IsVisible = hasData;
            _trendCard.IsVisible = hasData;

            RebuildCalendar();
            if (!hasData) return;

            RebuildSummary();
            RebuildDistribution();
            RebuildTrend();
        }

        // ---------------- Календарь ----------------

        private Dictionary<DateTime, List<Note>> BuildDayMap()
        {
            var map = new Dictionary<DateTime, List<Note>>();
            foreach (var note in _notes)
            {
                var day = note.Timestamp.ToLocalTime().Date;
                if (!map.TryGetValue(day, out var list))
                {
                    list = new List<Note>();
                    map[day] = list;
                }
                list.Add(note);
            }
            return map;
        }

        private void RebuildCalendar()
        {
            _monthLabel.Text = $"{Loc.Tr($"month_{_month.Month}")} {_month.Year}";

            _calendarGrid.Children.Clear();
            _calendarGrid.RowDefinitions.Clear();

            var dayMap = BuildDayMap();
            // Неделя начинается с понедельника.
            int offset = ((int)new DateTime(_month.Year, _month.Month, 1).DayOfWeek + 6) % 7;
            int days = DateTime.DaysInMonth(_month.Year, _month.Month);
            int rows = (offset + days + 6) / 7;

            for (int r = 0; r < rows; r++)
                _calendarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int day = 1; day <= days; day++)
            {
                var date = new DateTime(_month.Year, _month.Month, day);
                dayMap.TryGetValue(date, out var dayNotes);

                int index = offset + day - 1;
                _calendarGrid.Add(BuildDayCell(date, dayNotes), index % 7, index / 7);
            }
        }

        private static View BuildDayCell(DateTime date, List<Note>? dayNotes)
        {
            var stack = new VerticalStackLayout
            {
                Spacing = 3,
                Padding = new Thickness(0, 4, 0, 4),
                HorizontalOptions = LayoutOptions.Center
            };

            var chip = new Border
            {
                WidthRequest = 30,
                HeightRequest = 30,
                StrokeShape = new RoundRectangle { CornerRadius = 15 },
                StrokeThickness = date == DateTime.Now.Date ? 2 : 0,
                HorizontalOptions = LayoutOptions.Center
            };
            if (date == DateTime.Now.Date)
                chip.Stroke = Theme.Accent;

            if (dayNotes != null && dayNotes.Count > 0)
            {
                // Кружок дня окрашивает преобладающее настроение за него.
                var dominant = dayNotes
                    .GroupBy(n => n.Mood)
                    .OrderByDescending(g => g.Count())
                    .First().Key;

                var (_, fill) = MoodInfo(dominant);
                chip.BackgroundColor = fill;
                chip.Content = new Label
                {
                    Text = dominant,
                    FontSize = 13,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                };
            }

            var num = new Label
            {
                Text = date.Day.ToString(CultureInfo.InvariantCulture),
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center
            };
            Theme.BindColor(num, Label.TextColorProperty, Theme.TextLight, Theme.TextDark);

            stack.Children.Add(chip);
            stack.Children.Add(num);
            return stack;
        }

        // ---------------- Сводка ----------------

        private void RebuildSummary()
        {
            _summaryGrid.Children.Clear();

            int total = _notes.Count;
            int days = BuildDayMap().Count;
            string best = _notes
                .GroupBy(n => n.Mood)
                .OrderByDescending(g => g.Count())
                .First().Key;

            _summaryGrid.Add(StatCard(total.ToString(CultureInfo.InvariantCulture), Loc.Tr("summary_total")), 0, 0);
            _summaryGrid.Add(StatCard(days.ToString(CultureInfo.InvariantCulture), Loc.Tr("summary_days")), 1, 0);
            _summaryGrid.Add(StatCard(best, Loc.Tr("summary_best")), 2, 0);
        }

        private static View StatCard(string value, string caption)
        {
            var valueLabel = new Label
            {
                Text = value,
                FontSize = 24,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center
            };
            Theme.BindColor(valueLabel, Label.TextColorProperty, Theme.TextLight, Theme.TextDark);

            var captionLabel = Theme.Muted(caption, 11);
            captionLabel.HorizontalTextAlignment = TextAlignment.Center;

            var stack = new VerticalStackLayout { Spacing = 2, Padding = new Thickness(6, 8, 6, 8) };
            stack.Children.Add(valueLabel);
            stack.Children.Add(captionLabel);
            return stack;
        }

        // ---------------- Распределение ----------------

        private void RebuildDistribution()
        {
            _distributionPanel.Children.Clear();

            int total = _notes.Count;
            var groups = _notes
                .GroupBy(n => n.Mood)
                .OrderByDescending(g => g.Count())
                .ToList();

            foreach (var group in groups)
            {
                double pct = (double)group.Count() / total;
                var (_, fill) = MoodInfo(group.Key);

                var emoji = new Label
                {
                    Text = group.Key,
                    FontSize = 16,
                    WidthRequest = 28,
                    VerticalTextAlignment = TextAlignment.Center
                };

                var countLabel = Theme.Muted($"{group.Count()} · {pct.ToString("P0", CultureInfo.CurrentCulture)}", 12);
                countLabel.VerticalTextAlignment = TextAlignment.Center;

                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                row.Add(emoji, 0, 0);
                row.Add(BuildBar(pct, fill), 1, 0);
                row.Add(countLabel, 2, 0);

                _distributionPanel.Children.Add(row);
            }
        }

        // ---------------- Тренд ----------------

        private void RebuildTrend()
        {
            _trendPanel.Children.Clear();
            var dayMap = BuildDayMap();

            for (int i = 13; i >= 0; i--)
            {
                var date = _today.AddDays(-i);
                dayMap.TryGetValue(date, out var dayNotes);

                var dateLabel = Theme.Faint(date.ToString("dd.MM", CultureInfo.InvariantCulture), 11);
                dateLabel.VerticalTextAlignment = TextAlignment.Center;

                var row = new Grid { ColumnSpacing = 10 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                row.Add(dateLabel, 0, 0);

                if (dayNotes != null && dayNotes.Count > 0)
                {
                    double avg = dayNotes.Average(n => MoodInfo(n.Mood).Value);
                    var nearest = MoodScale
                        .OrderBy(m => Math.Abs(m.Value - avg))
                        .First();

                    row.Add(BuildBar(avg / 8.0, nearest.Fill), 1, 0);

                    var emoji = new Label
                    {
                        Text = nearest.Emoji,
                        FontSize = 14,
                        VerticalTextAlignment = TextAlignment.Center
                    };
                    row.Add(emoji, 2, 0);
                }

                _trendPanel.Children.Add(row);
            }
        }

        // ---------------- Хелперы ----------------

        private static View BuildBar(double ratio, Color fill)
        {
            var track = new Border
            {
                HeightRequest = 14,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 7 },
                HorizontalOptions = LayoutOptions.Fill
            };
            Theme.BindColor(track, Border.BackgroundColorProperty, Theme.ChipLight, Theme.ChipDark);

            var fillBar = new Border
            {
                HeightRequest = 14,
                WidthRequest = Math.Max(12, TrackWidth * ratio),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 7 },
                BackgroundColor = fill,
                HorizontalOptions = LayoutOptions.Start
            };

            var overlay = new Grid { HorizontalOptions = LayoutOptions.Fill };
            overlay.Children.Add(track);
            overlay.Children.Add(fillBar);
            return overlay;
        }

        private static (int Value, Color Fill) MoodInfo(string emoji)
        {
            foreach (var mood in MoodScale)
                if (mood.Emoji == emoji)
                    return (mood.Value, mood.Fill);
            return (5, UnknownFill);
        }

        private static readonly Color UnknownFill = Color.FromArgb("#9AA5B1");
    }
}
