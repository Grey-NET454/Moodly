using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Storage;
using Moodly_2V.Services.DataBase;

namespace Moodly_2V.Services
{
    /// <summary>
    /// Shared motion language for the app: press feedback, entrances and the idle
    /// sway of the floating dock. Only opacity and transforms are animated, so the
    /// compositor does the work and no layout pass is triggered.
    /// </summary>
    public static class Motion
    {
        // Timings: a tap must feel immediate, settling can be slower and springy.
        public const uint PressInMs = 80;
        public const uint PressOutMs = 200;
        public const uint HoverMs = 100;
        public const uint EnterMs = 140;
        public const uint CascadeStepMs = 30;
        public const uint ExitMs = 240;

        public const double PressScale = 0.955;
        public const double HoverScale = 1.035;

        const string EnabledKey = "Animations";

        static IDispatcherTimer? _floatTimer;
        static VisualElement? _floatTarget;

        /// <summary>Master switch; when off every helper degrades to a plain state change.</summary>
        public static bool Enabled { get; private set; } = true;

        public static void Init()
            => Enabled = MoodlyDataBase.GetSetting(EnabledKey, "True") == "True";

        public static void SetEnabled(bool value)
        {
            Enabled = value;
            MoodlyDataBase.SetSetting(EnabledKey, value ? "True" : "False");
            if (!value) StopFloat();
        }

        // ---- press feedback ----

        /// <summary>Adds the squeeze/spring/hover behaviour to a button (safe to call twice).</summary>
        public static void AttachPressFeedback(View view)
        {
            if (view == null) return;
            foreach (var behavior in view.Behaviors)
                if (behavior is Controls.PressFeedbackBehavior)
                    return;
            view.Behaviors.Add(new Controls.PressFeedbackBehavior());
        }

        /// <summary>Walks a subtree and adds press feedback to every button it finds.</summary>
        public static void AttachPressFeedbackInTree(VisualElement root)
        {
            if (root == null) return;

            if (root is Button or ImageButton)
                AttachPressFeedback((View)root);

            switch (root)
            {
                case ContentPage page when page.Content is VisualElement pc:
                    AttachPressFeedbackInTree(pc);
                    break;
                case Layout layout:
                    foreach (var child in layout.Children)
                        if (child is VisualElement childView)
                            AttachPressFeedbackInTree(childView);
                    break;
                // Border derives from ContentView, so it has to be matched first.
                case Border border when border.Content is VisualElement borderContent:
                    AttachPressFeedbackInTree(borderContent);
                    break;
                case ScrollView scroll when scroll.Content is VisualElement scrollContent:
                    AttachPressFeedbackInTree(scrollContent);
                    break;
                case ContentView contentView when contentView.Content is VisualElement inner:
                    AttachPressFeedbackInTree(inner);
                    break;
            }
        }

        /// <summary>Scale a button rests at when idle; the selected mood uses a value above 1.</summary>
        public static void SetRestScale(View view, double scale)
        {
            if (view == null) return;
            foreach (var behavior in view.Behaviors)
                if (behavior is Controls.PressFeedbackBehavior press)
                {
                    press.RestScale = scale;
                    press.Refresh();
                    return;
                }
            view.Scale = scale;
        }

        // ---- entrances ----

        /// <summary>Fades an element in while it slides up into place.</summary>
        public static async Task EnterAsync(VisualElement element, uint duration = EnterMs, uint delayMs = 0, double slideFrom = 18)
        {
            if (element == null) return;
            if (!Enabled)
            {
                Show(element);
                return;
            }

            // Hide immediately so a staggered element never flashes before its turn.
            element.Opacity = 0;
            element.TranslationY = slideFrom;

            if (delayMs > 0)
                await Task.Delay((int)delayMs);

            _ = element.FadeToAsync(1, duration, Easing.CubicOut);
            _ = element.TranslateToAsync(0, 0, duration, Easing.CubicOut);
        }

        /// <summary>Reveals a group one after another; all animations run concurrently.</summary>
        public static void EnterCascade(IEnumerable<VisualElement> elements, uint duration = EnterMs, uint stepMs = CascadeStepMs, double slideFrom = 18)
        {
            if (elements == null) return;

            if (!Enabled)
            {
                foreach (var element in elements)
                    Show(element);
                return;
            }

            uint delay = 0;
            foreach (var element in elements)
            {
                if (element == null) continue;
                _ = EnterAsync(element, duration, delay, slideFrom);
                delay += stepMs;
            }
        }

        /// <summary>Slides the dock in from below the window edge.</summary>
        public static async Task SlideInAsync(VisualElement element, double fromBelow = 44, uint duration = 340)
        {
            if (element == null) return;
            if (!Enabled)
            {
                Show(element);
                return;
            }

            element.Opacity = 0;
            element.TranslationY = fromBelow;
            _ = element.FadeToAsync(1, duration, Easing.SinOut);
            await element.TranslateToAsync(0, 0, duration, Easing.CubicOut);
        }

        /// <summary>Chat bubble entrance: it drifts in from the side it belongs to.</summary>
        public static void BubbleIn(View bubble, bool fromRight)
        {
            if (bubble == null) return;
            if (!Enabled)
            {
                bubble.Opacity = 1;
                bubble.TranslationX = 0;
                return;
            }

            bubble.Opacity = 0;
            bubble.TranslationX = fromRight ? 20 : -20;
            _ = bubble.FadeToAsync(1, EnterMs, Easing.CubicOut);
            _ = bubble.TranslateToAsync(0, 0, EnterMs, Easing.CubicOut);
        }

        /// <summary>One-shot acknowledgement pulse, used when an entry is saved.</summary>
        public static async Task PulseAsync(VisualElement element, double peak = 1.035, uint ms = 200)
        {
            if (element == null || !Enabled) return;
            await element.ScaleToAsync(peak, ms / 2, Easing.SinOut);
            await element.ScaleToAsync(1, ms - ms / 2, Easing.SinIn);
        }

        static void Show(VisualElement element)
        {
            if (element == null) return;
            element.Opacity = 1;
            element.TranslationY = 0;
            element.TranslationX = 0;
        }

        // ---- idle sway ----

        // Frame length for the sway. A 2 pixel drift looks smooth well below 60 fps,
        // and a repeating dispatcher timer is far cheaper than a compositor animation.
        const int FloatTickMs = 50;

        /// <summary>
        /// Gentle endless bob plus a fraction of a degree of tilt. Only one element
        /// sways at a time: a newer caller takes over and the previous one settles.
        /// Written as a dispatcher timer rather than a repeating Animation.Commit,
        /// because an endless commit on Windows keeps re-entering the XAML animation
        /// layer and eventually takes the process down.
        /// </summary>
        public static void StartFloat(VisualElement target, double bobPx = 1.6, double tiltDeg = 0.5, uint periodMs = 5400)
        {
            if (target == null || !Enabled) return;
            if (ReferenceEquals(_floatTarget, target) && _floatTimer != null) return;

            StopFloat();
            _floatTarget = target;

            var timer = target.Dispatcher.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(FloatTickMs);
            timer.IsRepeating = true;

            var started = DateTime.UtcNow;
            timer.Tick += (_, _) =>
            {
                if (!Enabled || !ReferenceEquals(_floatTarget, target))
                {
                    timer.Stop();
                    return;
                }

                // Elapsed phase keeps the wave continuous across page visits.
                double v = ((DateTime.UtcNow - started).TotalMilliseconds % periodMs) / periodMs;
                double angle = 2 * Math.PI * v;
                target.TranslationY = bobPx * Math.Sin(angle);
                target.Rotation = tiltDeg * Math.Sin(angle + Math.PI / 2);
            };

            _floatTimer = timer;
            timer.Start();
        }

        /// <summary>Stops the sway, but only if the given element is the one currently floating.</summary>
        public static void StopFloat(VisualElement target)
        {
            if (target == null || !ReferenceEquals(_floatTarget, target)) return;
            StopFloat();
        }

        public static void StopFloat()
        {
            if (_floatTimer != null)
            {
                _floatTimer.Stop();
                _floatTimer = null;
            }

            var target = _floatTarget;
            _floatTarget = null;
            if (target == null) return;

            target.TranslationY = 0;
            target.Rotation = 0;
        }
    }
}
