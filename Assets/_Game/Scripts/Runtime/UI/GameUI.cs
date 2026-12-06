using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GameJam
{
    /// <summary>
    /// JAM-069 game UI. One prefab (Prefabs/UI/GameUI.prefab) with three parts that find the Player at run time: the HUD (health bar that hides at full health,
    /// context hint), the tutorial prompt panel (presents TutorialPrompt zones) and the pause menu (Esc or gamepad Start: Resume, Restart from checkpoint, Quit).
    /// Layout is built by the editor menu World/Course/Rebuild GameUI Prefab; this script only drives the references it was given. Legacy uGUI Text is used because
    /// TextMeshPro essentials are not imported in this project.
    /// No statics beyond the TutorialPrompt events it subscribes to. Pausing sets timeScale 0 and AudioListener.pause, frees the cursor through
    /// PlayerCameraRig.SetMenuOpen (so the rig does not re-lock it on a click) and restores everything on resume, disable and destroy.
    /// </summary>
    public sealed class GameUI : MonoBehaviour
    {
        [Header("Links (found at run time when empty)")]
        [SerializeField] PlayerController player;
        [SerializeField] PlayerHealth health;
        [SerializeField] PlayerCameraRig cameraRig;
        [SerializeField] PlayerRopeSwing rope;
        [SerializeField] PlayerLedgeClimb ledge;

        [Header("Health bar")]
        [SerializeField] CanvasGroup healthGroup;
        [SerializeField] Image healthFill;
        [SerializeField] Text healthLabel;
        [SerializeField] Color fullColour = new Color(0.43f, 0.55f, 0.24f, 1f);
        [SerializeField] Color midColour = new Color(0.85f, 0.62f, 0.18f, 1f);
        [SerializeField] Color lowColour = new Color(0.72f, 0.2f, 0.14f, 1f);
        [Tooltip("Seconds the bar stays after the last change once health is full.")]
        [SerializeField, Min(0f)] float healthHideDelay = 3f;
        [SerializeField, Min(0.01f)] float fadeTime = 0.3f;

        [Header("Context hint")]
        [SerializeField] CanvasGroup hintGroup;
        [SerializeField] Text hintText;

        [Header("Tutorial prompt")]
        [SerializeField] CanvasGroup tutorialGroup;
        [SerializeField] Text tutorialTitle;
        [SerializeField] Text tutorialBody;

        [Header("Pause menu")]
        [SerializeField] Canvas pauseCanvas;
        [SerializeField] CanvasGroup pauseGroup;
        [SerializeField] Button resumeButton;
        [SerializeField] Button restartButton;
        [SerializeField] Button quitButton;

        public bool IsPaused { get; private set; }

        float healthTimer;
        float savedTimeScale = 1f;
        bool savedPause, savedCursorVisible;
        CursorLockMode savedCursorLock;
        string tutorialSource = "";
        TutorialPrompt tutorialShown;
        bool tutorialWantsGamepad;
        string hintSource = "";
        bool hintWantsGamepad;
        float findTimer;

        void Awake()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                es.transform.SetParent(transform, false);
            }
            SetGroup(healthGroup, 0f); SetGroup(hintGroup, 0f); SetGroup(tutorialGroup, 0f);
            SetGroup(pauseGroup, 0f);
            SetPauseVisible(false);
        }

        void OnEnable()
        {
            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (restartButton != null) restartButton.onClick.AddListener(RestartFromCheckpoint);
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
            TutorialPrompt.Shown += OnTutorialShown;
            TutorialPrompt.Dismissed += OnTutorialDismissed;
            if (TutorialPrompt.Current != null) OnTutorialShown(TutorialPrompt.Current);
        }

        void OnDisable()
        {
            if (resumeButton != null) resumeButton.onClick.RemoveListener(Resume);
            if (restartButton != null) restartButton.onClick.RemoveListener(RestartFromCheckpoint);
            if (quitButton != null) quitButton.onClick.RemoveListener(Quit);
            TutorialPrompt.Shown -= OnTutorialShown;
            TutorialPrompt.Dismissed -= OnTutorialDismissed;
            if (IsPaused) Resume();
            Unbind();
        }

        // ---- Linking ---------------------------------------------------------------------------------

        void TryBind(float dt)
        {
            if (player != null && health != null) return;
            findTimer -= dt;
            if (findTimer > 0f) return;
            findTimer = 0.5f;
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (player == null) return;
            if (health == null) { health = player.GetComponent<PlayerHealth>(); if (health != null) Bind(); }
            if (cameraRig == null) cameraRig = FindFirstObjectByType<PlayerCameraRig>();
            if (rope == null) rope = player.GetComponentInChildren<PlayerRopeSwing>();
            if (ledge == null) ledge = player.GetComponentInChildren<PlayerLedgeClimb>();
        }

        void Bind()
        {
            health.HealthChanged += OnHealthChanged;
            OnHealthChanged(health.Current, health.Max);
            healthTimer = healthHideDelay;
        }

        void Unbind()
        {
            if (health != null) health.HealthChanged -= OnHealthChanged;
        }

        void OnHealthChanged(float current, float max)
        {
            float n = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            if (healthFill != null)
            {
                healthFill.fillAmount = n;
                healthFill.color = n > 0.5f ? Color.Lerp(midColour, fullColour, (n - 0.5f) * 2f) : Color.Lerp(lowColour, midColour, n * 2f);
            }
            if (healthLabel != null) healthLabel.text = Mathf.CeilToInt(current) + " / " + Mathf.CeilToInt(max);
            healthTimer = healthHideDelay;
        }

        // ---- Frame -----------------------------------------------------------------------------------

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            TryBind(dt);
            if (PausePressed()) { if (IsPaused) Resume(); else Pause(); }

            UpdateHealth(dt);
            UpdateHint(dt);
            UpdateTutorial(dt);
            if (pauseGroup != null) Fade(pauseGroup, IsPaused ? 1f : 0f, dt);
            if (!IsPaused && pauseCanvas != null && pauseCanvas.enabled && pauseGroup != null && pauseGroup.alpha <= 0.001f) pauseCanvas.enabled = false;
        }

        static bool PausePressed()
        {
            Keyboard k = Keyboard.current;
            Gamepad g = Gamepad.current;
            return (k != null && k.escapeKey.wasPressedThisFrame) || (g != null && g.startButton.wasPressedThisFrame);
        }

        void UpdateHealth(float dt)
        {
            if (healthGroup == null) return;
            bool full = health == null || health.Current >= health.Max - 0.001f;
            if (full && healthTimer > 0f) healthTimer -= dt;
            Fade(healthGroup, (!full || healthTimer > 0f) && health != null ? 1f : 0f, dt);
        }

        void UpdateHint(float dt)
        {
            if (hintGroup == null || hintText == null) return;
            string wanted = "";
            if (rope != null && !IsPaused)
            {
                if (rope.IsSwinging && !rope.IsClimbing && !rope.IsToppingOut) wanted = "{Jump} Let go";
                else if (rope.AssistRope != null) wanted = "{Jump} Grab";
            }
            if (wanted.Length == 0 && ledge != null && !IsPaused && ledge.IsHangingOnLedge && ledge.CanClimbNow) wanted = "{Jump} Climb"; // JAM-075: only where there is room on top
            bool gp = InputHints.UsingGamepad;
            if (wanted.Length > 0 && (wanted != hintSource || gp != hintWantsGamepad))
            {
                hintSource = wanted; hintWantsGamepad = gp;
                hintText.text = InputHints.Resolve(wanted, InputHints.AssetFor(player));
            }
            else if (wanted.Length == 0) hintSource = "";
            Fade(hintGroup, wanted.Length > 0 ? 1f : 0f, dt);
        }

        // ---- Tutorial prompt -------------------------------------------------------------------------

        void OnTutorialShown(TutorialPrompt p) { tutorialShown = p; tutorialSource = ""; }
        void OnTutorialDismissed(TutorialPrompt p) { if (tutorialShown == p) tutorialShown = null; }

        void UpdateTutorial(float dt)
        {
            if (tutorialGroup == null) return;
            TutorialPrompt p = tutorialShown;
            if (p != null)
            {
                bool gp = InputHints.UsingGamepad;
                string key = p.Title + "\n" + p.Message;
                if (key != tutorialSource || gp != tutorialWantsGamepad)
                {
                    tutorialSource = key; tutorialWantsGamepad = gp;
                    InputActionAsset asset = InputHints.AssetFor(p.Player != null ? p.Player : player);
                    if (tutorialTitle != null)
                    {
                        tutorialTitle.text = InputHints.Resolve(p.Title, asset);
                        tutorialTitle.gameObject.SetActive(!string.IsNullOrEmpty(p.Title));
                    }
                    if (tutorialBody != null) tutorialBody.text = InputHints.Resolve(p.Message, asset);
                }
            }
            Fade(tutorialGroup, p != null ? 1f : 0f, dt);
        }

        // ---- Pause -----------------------------------------------------------------------------------

        public void Pause()
        {
            if (IsPaused) return;
            IsPaused = true;
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            savedPause = AudioListener.pause;
            savedCursorLock = Cursor.lockState;
            savedCursorVisible = Cursor.visible;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (cameraRig != null) cameraRig.SetMenuOpen(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetPauseVisible(true);
            if (EventSystem.current != null && resumeButton != null) EventSystem.current.SetSelectedGameObject(resumeButton.gameObject);
        }

        public void Resume()
        {
            if (!IsPaused) return;
            IsPaused = false;
            Time.timeScale = savedTimeScale;
            AudioListener.pause = savedPause;
            if (cameraRig != null) cameraRig.SetMenuOpen(false);
            else { Cursor.lockState = savedCursorLock; Cursor.visible = savedCursorVisible; }
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            SetPauseVisible(false); // the canvas fades out in Update (unscaled time)
        }

        public void RestartFromCheckpoint()
        {
            Resume();
            if (health != null) health.RespawnAtCheckpoint(true);
        }

        public void Quit()
        {
            Resume();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void SetPauseVisible(bool visible)
        {
            if (pauseCanvas != null) pauseCanvas.enabled = visible || (pauseGroup != null && pauseGroup.alpha > 0.001f);
            if (pauseGroup != null) { pauseGroup.interactable = visible; pauseGroup.blocksRaycasts = visible; }
            if (visible && pauseCanvas != null) pauseCanvas.enabled = true;
        }

        // ---- Helpers ---------------------------------------------------------------------------------

        void Fade(CanvasGroup g, float target, float dt) => g.alpha = Mathf.MoveTowards(g.alpha, target, dt / fadeTime);

        static void SetGroup(CanvasGroup g, float alpha) { if (g != null) g.alpha = alpha; }
    }
}
