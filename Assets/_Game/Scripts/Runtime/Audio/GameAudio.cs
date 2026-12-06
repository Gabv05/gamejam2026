using UnityEngine;
using UnityEngine.Audio;

namespace GameJam
{
    /// <summary>
    /// Mixer volume helper for the settings menu. Exposed parameters on GameMixer: MasterVolume, MusicVolume, SFXVolume, VoiceVolume,
    /// AmbienceVolume, FootstepsVolume (dB). User volumes are linear 0..1, saved in PlayerPrefs ("audio.vol.&lt;param&gt;"). Voice ducking is added on top
    /// of the user value for MusicVolume and SFXVolume (so a slider and the duck never fight over the same parameter).
    /// </summary>
    public static class GameAudio
    {
        public const string Master = "MasterVolume", Music = "MusicVolume", Sfx = "SFXVolume", Voice = "VoiceVolume", Ambience = "AmbienceVolume", Footsteps = "FootstepsVolume";
        public static readonly string[] AllParams = { Master, Music, Sfx, Voice, Ambience, Footsteps };

        static float duckMusicDb, duckSfxDb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { duckMusicDb = 0f; duckSfxDb = 0f; }

        public static float Db(float linear01) => linear01 <= 0.0001f ? -80f : Mathf.Max(-80f, 20f * Mathf.Log10(linear01));

        public static float GetUserVolume01(string param) => PlayerPrefs.GetFloat("audio.vol." + param, 1f);

        /// <summary>Settings-menu hook: stores and applies a 0..1 volume.</summary>
        public static void SetUserVolume01(AudioMixer mixer, string param, float value01)
        {
            PlayerPrefs.SetFloat("audio.vol." + param, Mathf.Clamp01(value01));
            Apply(mixer, param);
        }

        public static void ApplyAll(AudioMixer mixer)
        {
            for (int i = 0; i < AllParams.Length; i++) Apply(mixer, AllParams[i]);
        }

        public static void SetDuck(AudioMixer mixer, float musicDb, float sfxDb)
        {
            if (Mathf.Approximately(musicDb, duckMusicDb) && Mathf.Approximately(sfxDb, duckSfxDb)) return;
            duckMusicDb = musicDb; duckSfxDb = sfxDb;
            Apply(mixer, Music);
            Apply(mixer, Sfx);
        }

        static void Apply(AudioMixer mixer, string param)
        {
            if (mixer == null) return;
            float db = Db(GetUserVolume01(param));
            if (param == Music) db += duckMusicDb; else if (param == Sfx) db += duckSfxDb;
            mixer.SetFloat(param, Mathf.Clamp(db, -80f, 20f));
        }
    }
}
