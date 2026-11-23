namespace Moodly_2V
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();

            // On some platforms TabBar may appear at top; we set placement later via reflection to avoid compile-time dependency

            // register routes (optional)
            Routing.RegisterRoute("main", typeof(MainPage));
            Routing.RegisterRoute("entries", typeof(Pages.EntriesPage));
            Routing.RegisterRoute("bot", typeof(Pages.BotPage));
            Routing.RegisterRoute("settings", typeof(Pages.SettingsPage));
            Routing.RegisterRoute("stats", typeof(Pages.StatsPage));

            // ask for username on first launch
            if (!Services.UserService.HasName())
            {
                MainThread.BeginInvokeOnMainThread(async () =>
                {
                    var name = await DisplayPromptAsync(
                        Services.Localization.Loc.Tr("hello"),
                        Services.Localization.Loc.Tr("ask_name"),
                        Services.Localization.Loc.Tr("ok"),
                        Services.Localization.Loc.Tr("cancel"),
                        "", -1, Keyboard.Text);
                    if (!string.IsNullOrWhiteSpace(name))
                        Services.UserService.SetName(name.Trim());
                });
            }

            // Try to force TabBar placement to bottom on Windows using reflection to avoid compile-time platform API issues
            try
            {
                var wsShellType = Type.GetType("Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific.Shell, Microsoft.Maui.Controls");
                var tabBarPlacementType = Type.GetType("Microsoft.Maui.Controls.PlatformConfiguration.WindowsSpecific.TabBarPlacement, Microsoft.Maui.Controls");
                if (wsShellType != null && tabBarPlacementType != null)
                {
                    var setMethod = wsShellType.GetMethod("SetTabBarPlacement", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    if (setMethod != null)
                    {
                        var bottomValue = Enum.Parse(tabBarPlacementType, "Bottom");
                        setMethod.Invoke(null, new object[] { this, bottomValue });
                    }
                }
            }
            catch
            {
                // ignore if reflection fails on platforms where API differs
            }
        }

        // handlers called from control template buttons
        private async void OnHomeTab(object sender, EventArgs e)
        {
            await GoToAsync("//main");
        }

        private async void OnEntriesTab(object sender, EventArgs e)
        {
            await GoToAsync("//entries");
        }

        private async void OnBotTab(object sender, EventArgs e)
        {
            await GoToAsync("//bot");
        }

        private async void OnSettingsTab(object sender, EventArgs e)
        {
            await GoToAsync("//settings");
        }
    }
}
