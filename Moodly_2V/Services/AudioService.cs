using System;
using System.IO;
using System.Threading.Tasks;
using Moodly_2V.Services.DataBase;
#if WINDOWS
using Windows.Media.Core;
using Windows.Media.Playback;
#endif

namespace Moodly_2V.Services
{
    /// <summary>
    /// Background music (endless random loop over the bundled tracks) plus UI click sounds.
    /// Audio files live in Resources/Music and Resources/Sounds and ship as MauiAssets,
    /// which puts them in the app root next to the executable.
    ///
    /// Windows uses the OS MediaPlayer directly: Plugin.Maui.Audio ships net9.0 binaries and
    /// its WinRT projections fault (stack overflow) inside a net10.0 host.
    /// </summary>
    public static class AudioService
    {
        private const string MusicPrefKey = "BackgroundMusic";
        private const double MusicVolume = 0.28;
        private const double ClickVolume = 0.45;

        private static readonly string[] MusicTracks =
        {
            "background_music_1.mp3",
            "background_music_2.mp3",
            "background_music_3.mp3",
            "background_music_4.mp3",
            "vizya_room_theme.mp3"
        };

        private static readonly Random _random = new();
        private static bool _switching;

        public static bool IsMusicOn => MoodlyDataBase.GetSetting(MusicPrefKey, "True") == "True";

        public static async Task StartMusicAsync()
        {
            if (!IsMusicOn) return;
#if WINDOWS
            if (_switching || IsMusicPlaying) return;
            await PlayNextTrackAsync();
#else
            await PluginAudio.StartMusicAsync(ResolveAsset);
#endif
        }

        public static void StopMusic()
        {
#if WINDOWS
            if (_musicPlayer == null) return;
            _musicPlayer.MediaEnded -= OnTrackEnded;
            _musicPlayer.Pause();
            _musicPlayer.Dispose();
            _musicPlayer = null;
#else
            PluginAudio.StopMusic();
#endif
        }

        public static async Task SetMusicOnAsync(bool on)
        {
            MoodlyDataBase.SetSetting(MusicPrefKey, on ? "True" : "False");
            if (on) await StartMusicAsync();
            else StopMusic();
        }

        /// <summary>Plays the short button click sample. Fire-and-forget.</summary>
        public static void PlayClick()
        {
#if WINDOWS
            _ = PlayClickWindows();
#else
            PluginAudio.PlayClick();
#endif
        }

        private static string ResolveAsset(string fileName)
            => Path.Combine(AppContext.BaseDirectory, fileName);

#if WINDOWS
        private static MediaPlayer? _musicPlayer;

        public static bool IsMusicPlaying =>
            _musicPlayer?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;

        private static async Task PlayNextTrackAsync()
        {
            _switching = true;
            try
            {
                string track = MusicTracks[_random.Next(MusicTracks.Length)];
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(ResolveAsset(track));

                var player = new MediaPlayer { Volume = MusicVolume, AutoPlay = false };
                player.Source = MediaSource.CreateFromStorageFile(file);
                player.MediaEnded += OnTrackEnded;
                _musicPlayer = player;
                player.Play();
            }
            catch
            {
                // Unreadable asset: stay silent rather than crash the app.
                if (_musicPlayer != null)
                {
                    _musicPlayer.MediaEnded -= OnTrackEnded;
                    _musicPlayer.Dispose();
                    _musicPlayer = null;
                }
            }
            finally
            {
                _switching = false;
            }
        }

        private static void OnTrackEnded(MediaPlayer sender, object args)
        {
            sender.MediaEnded -= OnTrackEnded;
            sender.Dispose();
            if (ReferenceEquals(_musicPlayer, sender))
                _musicPlayer = null;

            if (!IsMusicOn) return;

            // Short breathing room between tracks, then keep the loop going on the UI thread.
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                await Task.Delay(1200);
                await PlayNextTrackAsync();
            });
        }

        private static async Task PlayClickWindows()
        {
            try
            {
                // The file lookup and the players are created once; a click then only
                // flips Play() on an idle pooled player, so the UI never waits on WinRT.
                var file = _clickFile ??= await Windows.Storage.StorageFile.GetFileFromPathAsync(ResolveAsset("button.wav"));

                if (_clickPlayers == null)
                {
                    _clickPlayers = new MediaPlayer[ClickPoolSize];
                    for (int i = 0; i < ClickPoolSize; i++)
                    {
                        _clickPlayers[i] = new MediaPlayer
                        {
                            Volume = ClickVolume,
                            AutoPlay = false,
                            Source = Windows.Media.Core.MediaSource.CreateFromStorageFile(file)
                        };
                    }
                }

                var player = _clickPlayers[_clickIndex];
                _clickIndex = (_clickIndex + 1) % ClickPoolSize;
                player.Position = TimeSpan.Zero;
                player.Play();
            }
            catch
            {
                // Sound feedback is optional; never break the UI over it.
            }
        }

        private const int ClickPoolSize = 4;
        private static Windows.Storage.StorageFile? _clickFile;
        private static MediaPlayer[]? _clickPlayers;
        private static int _clickIndex;
#endif
    }
}