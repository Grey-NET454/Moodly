using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;
using Moodly_2V.Services.DataBase;

namespace Moodly_2V.Services
{
    public static class ThemeService
    {
        const string Key = "Theme"; // "Light" or "Dark"

        public static void SetTheme(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "Dark";
            MoodlyDataBase.SetSetting(Key, name);
            ApplyTheme(name);
        }

        public static string GetTheme()
        {
            var value = MoodlyDataBase.GetSetting(Key, "Dark");
            return string.IsNullOrEmpty(value) ? "Dark" : value;
        }

        public static void ApplyTheme(string name)
        {
            if (Application.Current == null) return;
            if (name == "Light") Application.Current.UserAppTheme = AppTheme.Light;
            else Application.Current.UserAppTheme = AppTheme.Dark;
        }

        public static void Init()
        {
            ApplyTheme(GetTheme());
        }
    }
}
