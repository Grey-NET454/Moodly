using Microsoft.Maui.Storage;
using Moodly_2V.Services.DataBase;

namespace Moodly_2V.Services
{
    public static class UserService
    {
        public static string GetName() => MoodlyDataBase.GetUserName();
        public static void SetName(string name) => MoodlyDataBase.SetUserName(name ?? string.Empty);
        public static void ClearName() => MoodlyDataBase.SetUserName(string.Empty);
        public static bool HasName() => !string.IsNullOrEmpty(GetName());
    }
}
