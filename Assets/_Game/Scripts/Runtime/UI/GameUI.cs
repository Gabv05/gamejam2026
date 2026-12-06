using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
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

        [Header("Ending screen (JAM-082)")]
        [SerializeField] Canvas endingCanvas;
        [SerializeField] CanvasGroup endingGroup;
        [SerializeField] Text endingTitle;
        [SerializeField] Text endingTimeText;
        [SerializeField] Button playAgainButton;
        [SerializeField] Button endingQuitButton;
        [Tooltip("Seconds (real time) for the ending panel to fade in.")]
        [SerializeField, Min(0.05f)] float endingFadeTime = 1.5f;

        [Header("Minimap and objective arrow (JAM-086)")]
        [SerializeField] MinimapConfig minimapConfig;
        [SerializeField] CanvasGroup minimapGroup;
        [Tooltip("Circular frame (the mask). Its size sets the minimap size.")]
        [SerializeField] RectTransform mapFrame;
        [Tooltip("The baked map. Bigger than the frame so it can rotate without showing corners.")]
        [SerializeField] RawImage mapImage;
        [SerializeField] RectTransform northMark;
        [SerializeField] RectTransform mapObjectiveMarker;
        [SerializeField] GameObject mapPlate;
        [SerializeField] Text mapPlateText;
        [SerializeField] Text objectiveLabel;
        [SerializeField] CanvasGroup objectiveLayerGroup;
        [SerializeField] RectTransform objectiveLayer;
        [SerializeField] RectTransform targetMarker;
        [SerializeField] Text targetMarkerDistance;
        [SerializeField] RectTransform edgeArrow;
        [SerializeField] Text edgeArrowDistance;
        [Tooltip("Screen-edge margin (canvas units) kept clear by the edge arrow.")]
        [SerializeField, Min(0f)] float edgeMargin = 90f;
        [Tooltip("Marker and arrow fade out between these distances (metres).")]
        [SerializeField] Vector2 objectiveFadeDistance = new Vector2(3f, 9f);

        public bool IsPaused { get; private set; }
        /// <summary>True once the ending panel has been shown (until the scene reloads).</summary>
        public bool IsEnding { get; private set; }
        /// <summary>The live GameUI (null when none is enabled). Set in OnEnable, cleared in OnDisable.</summary>
        public static GameUI Current { get; private set; }

        Object hintOwner;
        string externalHint = "";
        float endingSavedTimeScale = 1f;
        bool endingSavedAudioPause, endingSavedCursorVisible, endingTimeFrozen;
        CursorLockMode endingSavedCursorLock;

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
            SetGroup(endingGroup, 0f);
            SetGroup(minimapGroup, 0f); SetGroup(objectiveLayerGroup, 0f);
            if (endingCanvas != null) endingCanvas.enabled = false;
        }

        void OnEnable()
        {
            Current = this;
            if (playAgainButton != null) playAgainButton.onClick.AddListener(PlayAgain);
            if (endingQuitButton != null) endingQuitButton.onClick.AddListener(Quit);
            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (restartButton != null) restartButton.onClick.AddListener(RestartFromCheckpoint);
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
            TutorialPrompt.Shown += OnTutorialShown;
            TutorialPrompt.Dismissed += OnTutorialDismissed;
            if (TutorialPrompt.Current != null) OnTutorialShown(TutorialPrompt.Current);
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            if (playAgainButton != null) playAgainButton.onClick.RemoveListener(PlayAgain);
            if (endingQuitButton != null) endingQuitButton.onClick.RemoveListener(Quit);
            RestoreEndingState();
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
            if (!IsEnding && PausePressed()) { if (IsPaused) Resume(); else Pause(); }

            UpdateHealth(dt);
            UpdateHint(dt);
            UpdateTutorial(dt);
            UpdateObjectives(dt);
            if (pauseGroup != null) Fade(pauseGroup, IsPaused ? 1f : 0f, dt);
            if (IsEnding && endingGroup != null) Fade(endingGroup, 1f, dt, endingFadeTime);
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
            if (wanted.Length == 0 && externalHint.Length > 0 && !IsPaused && !IsEnding) wanted = externalHint; // JAM-082: world prompts such as the golem summon point
            bool gp = InputHints.UsingGamepad;
            if (wanted.Length > 0 && (wanted != hintSource || gp != hintWantsGamepad))
            {
                hintSource = wanted; hintWantsGamepad = gp;
                hintText.text = InputHints.Resolve(wanted, InputHints.AssetFor(player));
            }
            else if (wanted.Length == 0) hintSource = "";
            Fade(hintGroup, wanted.Length > 0 ? 1f : 0f, dt);
        }

        /// <summary>Shows a world context hint (tokens like {Interact} resolve to the live binding) while no rope or ledge hint is active. One owner at a time; the latest caller wins.</summary>
        public void SetContextHint(Object owner, string text)
        {
            if (string.IsNullOrEmpty(text)) { ClearContextHint(owner); return; }
            hintOwner = owner;
            externalHint = text;
        }

        /// <summary>Removes the hint set by this owner. Ignored when another owner has since replaced it.</summary>
        public void ClearContextHint(Object owner)
        {
            if (hintOwner != owner) return;
            hintOwner = null;
            externalHint = "";
        }

        // ---- Minimap and objective arrow (JAM-086) ------------------------------------------------

        Camera viewCam;
        int shownDistance = -1;
        string shownLabel;

        /// <summary>Camera yaw in degrees (player yaw as fallback): the direction that is "up" on the minimap.</summary>
        float ViewYaw()
        {
            if (viewCam == null || !viewCam.isActiveAndEnabled) viewCam = Camera.main;
            if (viewCam != null) return viewCam.transform.eulerAngles.y;
            return player != null ? player.transform.eulerAngles.y : 0f;
        }

        void UpdateObjectives(float dt)
        {
            ObjectiveRoute route = ObjectiveRoute.Current;
            if (route != null && minimapConfig != null) route.MapConfig = minimapConfig;
            bool visible = player != null && !IsPaused && !IsEnding;
            bool hasMap = visible && minimapConfig != null && minimapGroup != null;
            if (minimapGroup != null) Fade(minimapGroup, hasMap ? 1f : 0f, dt);

            Vector3 pp = player != null ? player.transform.position : Vector3.zero;
            bool interior = minimapConfig != null && minimapConfig.IsInterior(pp);
            float yaw = visible ? ViewYaw() : 0f;
            Vector3 target = default;
            bool haveTarget = visible && route != null && route.TryGetTarget(pp, out target);

            if (hasMap) UpdateMinimap(pp, yaw, interior, haveTarget, target, route);

            // objective label (under the minimap)
            if (objectiveLabel != null)
            {
                string want = visible && route != null && route.CurrentPoint != null ? route.CurrentPoint.Label : "";
                if (want != shownLabel) { shownLabel = want; objectiveLabel.text = want; }
            }

            // screen marker / edge arrow
            if (objectiveLayerGroup == null) return;
            float dist = haveTarget ? Vector3.Distance(pp, target) : 0f;
            float fade = haveTarget ? Mathf.Clamp01((dist - objectiveFadeDistance.x) / Mathf.Max(0.1f, objectiveFadeDistance.y - objectiveFadeDistance.x)) : 0f;
            Fade(objectiveLayerGroup, fade, dt);
            if (!haveTarget) return;
            if (viewCam == null || !viewCam.isActiveAndEnabled) viewCam = Camera.main;
            if (viewCam == null || objectiveLayer == null) return;

            Vector3 sp = viewCam.WorldToScreenPoint(target + Vector3.up * 1.5f);
            bool behind = sp.z < 0f;
            Vector2 size = objectiveLayer.rect.size;
            Vector2 local = new Vector2((sp.x / Screen.width - 0.5f) * size.x, (sp.y / Screen.height - 0.5f) * size.y);
            if (behind) local = -local;
            float hx = size.x * 0.5f - edgeMargin, hy = size.y * 0.5f - edgeMargin;
            bool onScreen = !behind && Mathf.Abs(local.x) <= hx && Mathf.Abs(local.y) <= hy;
            int metres = Mathf.RoundToInt(dist);
            if (metres != shownDistance)
            {
                shownDistance = metres;
                if (targetMarkerDistance != null) targetMarkerDistance.text = metres + " m";
                if (edgeArrowDistance != null) edgeArrowDistance.text = metres + " m";
            }
            if (onScreen)
            {
                if (!targetMarker.gameObject.activeSelf) targetMarker.gameObject.SetActive(true);
                if (edgeArrow.gameObject.activeSelf) edgeArrow.gameObject.SetActive(false);
                targetMarker.anchoredPosition = local;
            }
            else
            {
                if (targetMarker.gameObject.activeSelf) targetMarker.gameObject.SetActive(false);
                if (!edgeArrow.gameObject.activeSelf) edgeArrow.gameObject.SetActive(true);
                Vector2 dir = local.sqrMagnitude < 1f ? Vector2.up : local.normalized;
                float k = Mathf.Min(hx / Mathf.Max(0.001f, Mathf.Abs(dir.x)), hy / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
                edgeArrow.anchoredPosition = dir * k;
                edgeArrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                if (edgeArrowDistance != null)
                {
                    edgeArrowDistance.rectTransform.localRotation = Quaternion.Inverse(edgeArrow.localRotation); // text stays upright
                }
            }
        }

        void UpdateMinimap(Vector3 pp, float yaw, bool interior, bool haveTarget, Vector3 target, ObjectiveRoute route)
        {
            MinimapConfig cfg = minimapConfig;
            bool drawMap = !interior && cfg.texture != null && mapImage != null && mapFrame != null;
            if (mapImage != null) mapImage.enabled = drawMap;
            if (mapPlate != null)
            {
                bool plate = interior || cfg.texture == null;
                if (mapPlate.activeSelf != plate) mapPlate.SetActive(plate);
                if (mapPlateText != null && plate) mapPlateText.text = interior ? "Inside temple" : "No map";
            }
            float radius = mapFrame != null ? mapFrame.rect.width * 0.5f : 90f;
            float sinY = Mathf.Sin(yaw * Mathf.Deg2Rad), cosY = Mathf.Cos(yaw * Mathf.Deg2Rad);
            if (drawMap)
            {
                float scale = mapImage.rectTransform.rect.width / Mathf.Max(1f, mapFrame.rect.width);
                float w = cfg.viewRadius * 2f * scale; // metres across the (larger, rotating) image
                Vector2 c = cfg.WorldToUV(pp), s = cfg.Size;
                Vector2 uvSize = new Vector2(w / Mathf.Max(0.01f, s.x), w / Mathf.Max(0.01f, s.y));
                mapImage.texture = cfg.texture;
                mapImage.uvRect = new Rect(c - uvSize * 0.5f, uvSize);
                mapImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, yaw);
            }
            if (northMark != null) { northMark.gameObject.SetActive(!interior); northMark.anchoredPosition = new Vector2(-sinY, cosY) * radius * 0.86f; }
            if (mapObjectiveMarker != null)
            {
                bool show = haveTarget && !interior;
                if (mapObjectiveMarker.gameObject.activeSelf != show) mapObjectiveMarker.gameObject.SetActive(show);
                if (show)
                {
                    Vector3 d = target - pp;
                    Vector2 m = new Vector2(d.x * cosY - d.z * sinY, d.x * sinY + d.z * cosY) / cfg.viewRadius * radius;
                    float max = radius * 0.9f;
                    if (m.magnitude > max) m = m.normalized * max;
                    mapObjectiveMarker.anchoredPosition = m;
                }
            }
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

        // ---- Ending (JAM-082) ------------------------------------------------------------------------

        /// <summary>
        /// Final screen: locks the player the way the pause menu does (timeScale 0, audio paused, cursor freed through the camera rig), fades in the
        /// "You escaped the valley" panel with the run time (scaled seconds since the scene loaded, so paused time is excluded). Safe to call twice.
        /// </summary>
        public void ShowEnding()
        {
            if (IsEnding) return;
            if (IsPaused) Resume();
            IsEnding = true;
            externalHint = ""; hintOwner = null;
            float run = Time.timeSinceLevelLoad;
            int total = Mathf.Max(0, Mathf.FloorToInt(run));
            if (endingTimeText != null) endingTimeText.text = "Run time  " + (total / 60) + ":" + (total % 60).ToString("00");
            endingSavedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            endingSavedAudioPause = AudioListener.pause;
            endingSavedCursorLock = Cursor.lockState;
            endingSavedCursorVisible = Cursor.visible;
            endingTimeFrozen = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            if (cameraRig != null) cameraRig.SetMenuOpen(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (endingCanvas != null) endingCanvas.enabled = true;
            if (endingGroup != null) { endingGroup.alpha = 0f; endingGroup.interactable = true; endingGroup.blocksRaycasts = true; }
            if (EventSystem.current != null && playAgainButton != null) EventSystem.current.SetSelectedGameObject(playAgainButton.gameObject);
        }

        /// <summary>Reloads the scene this UI lives in. timeScale and audio are restored first; per-run state (golem bridge, checkpoints, abilities set by the scene) starts fresh.</summary>
        public void PlayAgain()
        {
            RestoreEndingState();
            Scene scene = gameObject.scene;
            if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex, LoadSceneMode.Single);
            else SceneManager.LoadScene(scene.path, LoadSceneMode.Single);
        }

        void RestoreEndingState()
        {
            if (!endingTimeFrozen) return;
            endingTimeFrozen = false;
            Time.timeScale = endingSavedTimeScale;
            AudioListener.pause = endingSavedAudioPause;
            if (cameraRig != null) cameraRig.SetMenuOpen(false);
            Cursor.lockState = endingSavedCursorLock;
            Cursor.visible = endingSavedCursorVisible;
        }

        void SetPauseVisible(bool visible)
        {
            if (pauseCanvas != null) pauseCanvas.enabled = visible || (pauseGroup != null && pauseGroup.alpha > 0.001f);
            if (pauseGroup != null) { pauseGroup.interactable = visible; pauseGroup.blocksRaycasts = visible; }
            if (visible && pauseCanvas != null) pauseCanvas.enabled = true;
        }

        // ---- Helpers ---------------------------------------------------------------------------------

        void Fade(CanvasGroup g, float target, float dt) => g.alpha = Mathf.MoveTowards(g.alpha, target, dt / fadeTime);
        static void Fade(CanvasGroup g, float target, float dt, float time) => g.alpha = Mathf.MoveTowards(g.alpha, target, dt / time);

        static void SetGroup(CanvasGroup g, float alpha) { if (g != null) g.alpha = alpha; }
    }
}
