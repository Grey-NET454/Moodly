#if !WINDOWS
using System;
using System.Threading.Tasks;
using Plugin.Maui.Audio;

namespace Moodly_2V.Services
{
    /// <summary>
    /// Mobile/desktop fallback that uses Plugin.Maui.Audio (MediaPlayer-backed on Android,
    /// AVAudioPlayer on iOS/macOS). Windows has its own implementation in AudioService.
    /// </summary>
    internal static class PluginAudio
    {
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
        private static IAudioPlayer? _musicPlayer;
        private static bool _switching;

        public static bool IsMusicPlaying => _musicPlayer?.IsPlaying == true;

        public static async Task StartMusicAsync(Func<string, string> pathResolver)
        {
            if (_switching || IsMusicPlaying) return;
            await PlayNextTrackAsync(pathResolver);
        }

        public static void StopMusic()
        {
            if (_musicPlayer == null) return;
            _musicPlayer.PlaybackEnded -= OnTrackEnded;
            _musicPlayer.Stop();
            _musicPlayer.Dispose();
            _musicPlayer = null;
        }

        public static async Task PlayNextTrackAsync(Func<string, string> pathResolver)
        {
            _switching = true;
            try
            {
                string track = MusicTracks[_random.Next(MusicTracks.Length)];
                var stream = await FileSystem.OpenAppPackageFileAsync(track);
                var player = AudioManager.Current.CreatePlayer(stream);
                player.Volume = MusicVolume;
                player.PlaybackEnded += OnTrackEnded;
                _musicPlayer = player;
                player.Play();
            }
            catch
            {
                _musicPlayer = null;
            }
            finally
            {
                _switching = false;
            }
        }

        private static async void OnTrackEnded(object? sender, EventArgs e)
        {
            if (sender is IAudioPlayer player)
            {
                player.PlaybackEnded -= OnTrackEnded;
                player.Dispose();
            }

            if (ReferenceEquals(_musicPlayer, sender))
                _musicPlayer = null;

            if (!AudioService.IsMusicOn) return;

            await Task.Delay(1200);
            await PlayNextTrackAsync(_ => string.Empty);
        }

        public static async void PlayClick()
        {
            try
            {
                var stream = await FileSystem.OpenAppPackageFileAsync("button.wav");
                var player = AudioManager.Current.CreatePlayer(stream);
                player.Volume = ClickVolume;
                player.PlaybackEnded += (_, _) => player.Dispose();
                player.Play();
            }
            catch
            {
                // feedback sound is best-effort
            }
        }
    }
}
#endif