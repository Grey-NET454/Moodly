using Microsoft.Extensions.DependencyInjection;
using System.IO;

namespace Moodly_2V
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();

            // Surface unexpected failures to the local log while developing.
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                LogError("AppDomain", args.ExceptionObject as Exception);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, args) =>
                LogError("Task", args.Exception);

            // Local SQLite is the single source of truth for all app data;
            // create/upgrade the schema before any service reads from it.
            Services.DataBase.MoodlyDataBase.Initialize();

            // restore the saved UI language (and culture) before any page is built
            Services.Localization.Loc.Init();

            // apply saved theme
            Services.ThemeService.Init();
            // restore the animation preference before any page builds motion
            Services.Motion.Init();
        }

        protected override void OnSleep()
        {
            base.OnSleep();
            // App is going to the background — release the LLM weights so other
            // apps aren't starved of RAM on low-memory devices.
            Services.Vizya.VizyaLlmService.Sleep();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            try
            {
                var window = new Window(new AppShell())
                {
                    Title = "Moodly"
                };

                // Background music follows the saved preference.
                window.Created += (_, _) => _ = Services.AudioService.StartMusicAsync();

#if WINDOWS
                // ESC closes the app like a classic desktop window would.
                // The hook goes on the native window's root element; the root can
                // still be null right after the handler is created, so retry on
                // first activation.
                bool keyboardHooked = false;
                void HookEscape()
                {
                    if (keyboardHooked) return;
                    if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window nativeWindow)
                        return;
                    if (nativeWindow.Content is not Microsoft.UI.Xaml.UIElement root)
                        return;

                    root.PreviewKeyDown += (_, args) =>
                    {
                        if (args.Key == global::Windows.System.VirtualKey.Escape)
                        {
                            args.Handled = true;
                            nativeWindow.Close();
                        }
                    };
                    keyboardHooked = true;
                }

                window.HandlerChanged += (_, _) => HookEscape();
                window.Activated += (_, _) => HookEscape();
#endif

                return window;
            }
            catch (Exception ex)
            {
                LogError("CreateWindow", ex);
                throw;
            }
        }

        private static void LogError(string source, Exception? ex)
        {
            try
            {
                var path = Path.Combine(FileSystem.AppDataDirectory, "startup-error.log");
                File.AppendAllText(path, $"[{DateTime.Now:O}] {source}: {ex}{Environment.NewLine}");
            }
            catch
            {
                // logging must never crash the app
            }
        }
    }
}