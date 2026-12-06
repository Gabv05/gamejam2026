using UnityEngine;

namespace GameJam
{
    /// <summary>
    /// Looping 2D ambience bed (prefab JungleAmbience). Fades in on enable, restarts cleanly after disable/enable, and warns once when the scene has no AudioListener.
    /// Place one instance anywhere in the scene (position does not matter: the source is 2D).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class AmbienceBed : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] float targetVolume = 0.5f;
        [SerializeField, Min(0f)] float fadeInSeconds = 2f;

        AudioSource source;
        float t;

        void OnEnable()
        {
            source = GetComponent<AudioSource>();
            if (source.clip == null)
            {
                Debug.LogWarning($"{nameof(AmbienceBed)} on '{name}' has no clip; ambience is silent.", this);
                enabled = false;
                return;
            }
            if (FindAnyObjectByType<AudioListener>() == null)
                Debug.LogWarning($"{nameof(AmbienceBed)}: no AudioListener in the loaded scenes, nothing will be heard (the camera normally carries one).", this);
            source.loop = true;
            source.volume = fadeInSeconds > 0f ? 0f : targetVolume;
            t = 0f;
            if (!source.isPlaying) source.Play();
        }

        void Update()
        {
            if (t >= fadeInSeconds) return;
            t += Time.unscaledDeltaTime;
            source.volume = fadeInSeconds > 0f ? targetVolume * Mathf.Clamp01(t / fadeInSeconds) : targetVolume;
        }

        void OnDisable()
        {
            if (source != null) source.Stop();
        }
    }
}
