using System.Media;

namespace Wellbeing.Services
{
    public static class SoundNotifier
    {
        public static void PlayBreakStart(bool enabled)
        {
            if (!enabled) return;
            TryPlay(SystemSounds.Asterisk);
        }

        public static void PlayBreakEnd(bool enabled)
        {
            if (!enabled) return;
            TryPlay(SystemSounds.Exclamation);
        }

        public static void PlayLimitReached(bool enabled)
        {
            if (!enabled) return;
            TryPlay(SystemSounds.Exclamation);
        }

        private static void TryPlay(SystemSound sound)
        {
            try
            {
                sound.Play();
            }
            catch
            {
                // Ignore playback failures when audio device is unavailable
            }
        }
    }
}
