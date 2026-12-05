using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Moodly_2V.Services.Mods;

namespace Moodly_2V.Services
{
    /// <summary>
    /// Palette and factories for building theme-aware UI from C# code.
    /// Uses MAUI's public SetAppThemeColor / SetAppTheme extensions.
    /// </summary>
    public static class Theme
    {
        // ---- Palette ----
        public static Color PageBgLight => ModColor("background", "#F5F6FB");
        public static Color PageBgDark => ModColor("background", "#0B0F19");

        public static readonly Color CardLight = Color.FromArgb("#FFFFFF");
        public static readonly Color CardDark = Color.FromArgb("#151B2B");

        public static readonly Color LineLight = Color.FromArgb("#E6E8F0");
        public static readonly Color LineDark = Color.FromArgb("#262F44");

        public static readonly Color TextLight = Color.FromArgb("#1A1A2E");
        public static readonly Color TextDark = Color.FromArgb("#EEF2F7");

        public static readonly Color MutedLight = Color.FromArgb("#667085");
        public static readonly Color MutedDark = Color.FromArgb("#94A3B8");

        public static readonly Color FaintLight = Color.FromArgb("#98A2B3");
        public static readonly Color FaintDark = Color.FromArgb("#64748F");

        public static readonly Color FieldLight = Color.FromArgb("#F4F5FA");
        public static readonly Color FieldDark = Color.FromArgb("#0F1620");

        public static readonly Color ChipLight = Color.FromArgb("#F1F2F8");
        public static readonly Color ChipDark = Color.FromArgb("#1E2638");

        public static Color Accent => ModColor("accent", "#6C63FF");
        public static readonly Color AccentSoftLight = Color.FromArgb("#ECEBFF");
        public static readonly Color AccentSoftDark = Color.FromArgb("#212850");

        public static readonly Color Danger = Color.FromArgb("#E5484D");

        /// Keeps content readable on wide desktop windows.
        public const double ContentMaxWidth = 520;

        // ---- Helpers ----

        private static Color ModColor(string key, string fallback)
        {
            string? value = ModPackageService.GetThemeColor(key);
            return value == null ? Color.FromArgb(fallback) : Color.FromArgb(value);
        }

        /// <summary>Applies a light/dark color pair to any color property on a bindable object.</summary>
        public static void BindColor(BindableObject target, BindableProperty property, Color light, Color dark)
        {
            target.SetAppThemeColor(property, light, dark);
        }

        /// <summary>Applies a light/dark pair to any property.</summary>
        public static void Bind<T>(BindableObject target, BindableProperty property, T light, T dark)
        {
            target.SetAppTheme(property, light, dark);
        }

        public static void ApplyPage(ContentPage page)
        {
            if (page == null) return;

            // Colour first: it shows for the moment before the artwork is decoded.
            BindColor(page, VisualElement.BackgroundColorProperty, PageBgLight, PageBgDark);
        }

        /// <summary>
        /// Accent track, visible off-track and a white knob in both states.
        /// On Windows the on-state knob is painted by a WinUI theme resource that
        /// ignores ThumbColor and renders nearly black in the light theme, so it
        /// has to be overridden on the native control.
        /// </summary>
        public static void StyleSwitch(Switch toggle)
        {
            if (toggle == null) return;

            BindColor(toggle, Switch.OnColorProperty, Accent, Accent);
            BindColor(toggle, Switch.OffColorProperty, LineLight, LineDark);
            toggle.ThumbColor = Colors.White;

#if WINDOWS
            toggle.HandlerChanged += (_, _) =>
            {
                if (toggle.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.ToggleSwitch native)
                {
                    var white = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
                    native.Resources["ToggleSwitchOnForeground"] = white;
                    native.Resources["ToggleSwitchOnBorderForeground"] = white;
                }
            };
#endif
        }

        /// <summary>
        /// Full-window artwork, one image per theme, to be placed as the first child
        /// of a page's root layout. A plain Image is used instead of
        /// Page.BackgroundImageSource, which crashed the WinUI backend on this SDK.
        /// The image never takes input, so it cannot swallow taps.
        /// Sources are decoded once and shared by every page, so switching
        /// pages never re-decodes the artwork and never flashes.
        /// </summary>
        private static ImageSource? _backdropLight;
        private static ImageSource? _backdropDark;

        public static Image Backdrop()
        {
            _backdropLight ??= ImageSource.FromFile("background_light.png");
            _backdropDark ??= ImageSource.FromFile("background_dark.png");

            var image = new Image
            {
                Aspect = Aspect.AspectFill,
                InputTransparent = true,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill
            };

            image.SetAppTheme(Image.SourceProperty, _backdropLight, _backdropDark);

            return image;
        }
        /// <summary>Centers a view and caps its width.</summary>
        public static T Centered<T>(this T layout) where T : View
        {
            layout.MaximumWidthRequest = ContentMaxWidth;
            layout.HorizontalOptions = LayoutOptions.Center;
            return layout;
        }

        /// <summary>Translucent panel so plain text stays readable over the artwork.</summary>
        public static Border Scrim(View content, int radius = 18, double padding = 14)
        {
            var border = new Border
            {
                Content = content,
                Padding = padding,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = radius }
            };
            BindColor(border, Border.BackgroundColorProperty,
                Color.FromArgb("#F2FFFFFF"), Color.FromArgb("#B3151B2B"));
            return border;
        }

        public static Border Card(View content, int radius = 20, double padding = 16)
        {
            var card = new Border
            {
                Content = content,
                Padding = padding,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = radius }
            };
            BindColor(card, Border.BackgroundColorProperty, CardLight, CardDark);
            BindColor(card, Border.StrokeProperty, LineLight, LineDark);
            return card;
        }

        public static Label Muted(string text, double size = 13)
        {
            var label = new Label { Text = text, FontSize = size };
            BindColor(label, Label.TextColorProperty, MutedLight, MutedDark);
            return label;
        }

        public static Label Faint(string text, double size = 12)
        {
            var label = new Label { Text = text, FontSize = size };
            BindColor(label, Label.TextColorProperty, FaintLight, FaintDark);
            return label;
        }

        public static Label SectionTitle(string text)
        {
            var label = new Label { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold };
            BindColor(label, Label.TextColorProperty, MutedLight, MutedDark);
            return label;
        }

        public static Button PrimaryButton(string text)
        {
            var button = new Button
            {
                Text = text,
                TextColor = Colors.White,
                BackgroundColor = Accent,
                CornerRadius = 14,
                FontSize = 14,
                FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(16, 10),
                MinimumHeightRequest = 44
            };
            Motion.AttachPressFeedback(button);
            return button;
        }

        public static Button GhostButton(string text)
        {
            var button = new Button
            {
                Text = text,
                CornerRadius = 14,
                FontSize = 14,
                Padding = new Thickness(14, 10),
                MinimumHeightRequest = 44
            };
            BindColor(button, Button.TextColorProperty, TextLight, TextDark);
            BindColor(button, VisualElement.BackgroundColorProperty, ChipLight, ChipDark);
            Motion.AttachPressFeedback(button);
            return button;
        }

        public static Button DangerButton(string text)
        {
            var button = new Button
            {
                Text = text,
                TextColor = Colors.White,
                BackgroundColor = Color.FromArgb("#E5484D"),
                CornerRadius = 14,
                FontSize = 14,
                Padding = new Thickness(14, 10),
                MinimumHeightRequest = 44
            };
            Motion.AttachPressFeedback(button);
            return button;
        }

        /// <summary>Entry wrapped in a themed rounded container.</summary>
        public static Border Field(Entry entry, int radius = 14)
        {
            entry.BackgroundColor = Colors.Transparent;
            entry.MinimumHeightRequest = 40;
            var border = new Border
            {
                Content = entry,
                Padding = new Thickness(12, 2),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = radius }
            };
            BindColor(border, Border.BackgroundColorProperty, FieldLight, FieldDark);
            BindColor(border, Border.StrokeProperty, LineLight, LineDark);
            return border;
        }

        /// <summary>Round avatar showing the first letter of a name.</summary>
        public static Border LetterAvatar(string letter, Color background, int size = 40)
        {
            var avatar = new Border
            {
                WidthRequest = size,
                HeightRequest = size,
                StrokeThickness = 0,
                BackgroundColor = background,
                StrokeShape = new RoundRectangle { CornerRadius = size / 2 }
            };
            var firstLetter = string.IsNullOrEmpty(letter) ? "?" : letter.Substring(0, 1).ToUpperInvariant();
            avatar.Content = new Label
            {
                Text = firstLetter,
                TextColor = Colors.White,
                FontSize = size * 0.42,
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
            return avatar;
        }
    }
}