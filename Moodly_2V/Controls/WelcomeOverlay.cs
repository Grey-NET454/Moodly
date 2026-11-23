using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Moodly_2V.Services;
using Moodly_2V.Services.Localization;

namespace Moodly_2V.Controls
{
    /// <summary>
    /// Full-window greeting shown once per app session: the mark pops in, the word
    /// mark and tagline follow, then the whole layer dissolves into the page.
    /// </summary>
    public class WelcomeOverlay : ContentView
    {
        readonly Border _mark;
        readonly Label _title;
        readonly Label _tagline;

        public WelcomeOverlay()
        {
            // No backdrop of its own: the page artwork shows through, so the
            // greeting sits on the same background and dissolving leaves no seam.
            BackgroundColor = Colors.Transparent;

            var logo = new Image
            {
                Source = "vizya_bot_btn.png",
                WidthRequest = 46,
                HeightRequest = 46,
                Aspect = Aspect.AspectFit,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            };

            _mark = new Border
            {
                WidthRequest = 84,
                HeightRequest = 84,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 26 },
                BackgroundColor = Theme.Accent,
                Content = logo,
                HorizontalOptions = LayoutOptions.Center
            };
            _mark.Shadow = new Shadow { Brush = Theme.Accent, Offset = new Point(0, 10), Radius = 26, Opacity = 0.35f };

            _title = new Label
            {
                Text = "Moodly",
                FontSize = 34,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center
            };
            Theme.BindColor(_title, Label.TextColorProperty, Theme.TextLight, Theme.TextDark);

            _tagline = Theme.Muted(Loc.Tr("tagline"), 14);
            _tagline.HorizontalTextAlignment = TextAlignment.Center;

            var stack = new VerticalStackLayout
            {
                Spacing = 12,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            };
            stack.Children.Add(_mark);
            stack.Children.Add(_title);
            stack.Children.Add(_tagline);

            Content = stack;
            IsVisible = false;
        }

        /// <summary>Plays the intro. Returns after the overlay has dissolved away.</summary>
        public async System.Threading.Tasks.Task PlayAsync()
        {
            if (!Motion.Enabled)
            {
                IsVisible = false;
                return;
            }

            IsVisible = true;
            Opacity = 1;
            Scale = 1;

            _mark.Scale = 0.55;
            _mark.Opacity = 0;
            _title.Opacity = 0;
            _title.TranslationY = 16;
            _tagline.Opacity = 0;

            _ = _mark.FadeToAsync(1, 260, Easing.SinOut);
            _ = _mark.ScaleToAsync(1, 620, Easing.SpringOut);

            await Task.Delay(200);
            _ = _title.FadeToAsync(1, 280, Easing.CubicOut);
            _ = _title.TranslateToAsync(0, 0, 320, Easing.CubicOut);

            await Task.Delay(220);
            await _tagline.FadeToAsync(1, 280, Easing.CubicOut);

            await Task.Delay(620);

            // Dissolve: fade out while lifting slightly, so the page reads as "behind" it.
            _ = this.FadeToAsync(0, Motion.ExitMs, Easing.SinIn);
            await this.ScaleToAsync(1.04, Motion.ExitMs, Easing.SinIn);

            IsVisible = false;
            Scale = 1;
        }
    }
}
