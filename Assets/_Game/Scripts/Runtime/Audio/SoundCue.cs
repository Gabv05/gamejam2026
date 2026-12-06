using System;
using UnityEngine;
using UnityEngine.Audio;

namespace GameJam
{
    /// <summary>
    /// One sound event as data: candidate clips, random volume and pitch ranges, a cooldown, the mixer group and the 2D/3D setup.
    /// Tunables only: per-play state (last play time) lives on the player of the cue, never here.
    /// </summary>
    [CreateAssetMenu(menuName = "GameJam/Audio/Sound Cue", fileName = "Cue_New")]
    public sealed class SoundCue : ScriptableObject
    {
        public AudioClip[] clips = new AudioClip[0];
        [Tooltip("Random volume range (linear 0..1).")] public Vector2 volume = new Vector2(0.9f, 1f);
        [Tooltip("Random pitch range (1 = authored).")] public Vector2 pitch = new Vector2(0.97f, 1.03f);
        [Tooltip("Seconds before this cue can play again.")] [Min(0f)] public float cooldown = 0.3f;
        [Range(0f, 1f), Tooltip("Probability a trigger actually plays (variety for repeated grunts).")] public float playChance = 1f;
        public AudioMixerGroup group;
        [Range(0f, 1f), Tooltip("0 = 2D, 1 = fully 3D.")] public float spatialBlend = 0f;
        [Min(0.01f)] public float minDistance = 3f;
        [Min(0.01f)] public float maxDistance = 30f;
        [Range(0, 256), Tooltip("AudioSource priority: 0 most important, 256 least.")] public int priority = 128;
        public bool loop;
        [Tooltip("Voice lines share one voice channel: one at a time.")] public bool isVoice;
        [Tooltip("A voice line interrupts a playing line only when its priority is equal or higher.")] public int voicePriority;

        [NonSerialized] int lastIndex = -1;

        /// <summary>Random clip, never the same as the previous pick when there is a choice. Null when there is no usable clip.</summary>
        public AudioClip Pick()
        {
            int n = clips != null ? clips.Length : 0;
            if (n == 0) return null;
            int usable = 0, only = -1;
            for (int i = 0; i < n; i++) if (clips[i] != null) { usable++; only = i; }
            if (usable == 0) return null;
            if (usable == 1) { lastIndex = only; return clips[only]; }
            int pick;
            int guard = 0;
            do { pick = UnityEngine.Random.Range(0, n); } while ((clips[pick] == null || pick == lastIndex) && ++guard < 16);
            if (clips[pick] == null) pick = only;
            lastIndex = pick;
            return clips[pick];
        }

        public float RandomVolume() => UnityEngine.Random.Range(Mathf.Min(volume.x, volume.y), Mathf.Max(volume.x, volume.y));
        public float RandomVolumeMid() => 0.5f * (volume.x + volume.y);
        /// <summary>Random pitch that differs from <paramref name="last"/> by at least <paramref name="minDelta"/> when the range allows it.</summary>
        public float RandomPitchAvoiding(float last, float minDelta)
        {
            float lo = Mathf.Min(pitch.x, pitch.y), hi = Mathf.Max(pitch.x, pitch.y);
            for (int i = 0; i < 6; i++)
            {
                float p = UnityEngine.Random.Range(lo, hi);
                if (Mathf.Abs(p - last) >= minDelta) return p;
            }
            return last - lo > hi - last ? lo : hi; // range too narrow to avoid: take the far end
        }
        public float RandomPitch() => UnityEngine.Random.Range(Mathf.Min(pitch.x, pitch.y), Mathf.Max(pitch.x, pitch.y));
    }
}
