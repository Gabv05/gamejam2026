using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-069: builds Prefabs/UI/GameUI.prefab (HUD, tutorial prompt, pause menu; parchment and wood) and adds it to the open scene on request.
    /// "World/Course/Add GameUI To Scene" is for the scene owner; it marks the scene dirty and does not save. Re-running the prefab build overwrites the prefab (instances keep working).
    /// </summary>
    public static class GameUIBuilder
    {
        public const string PrefabPath = "Assets/_Game/Prefabs/UI/GameUI.prefab";
        static readonly Color Wood = new Color(0.23f, 0.16f, 0.10f, 0.96f);
        static readonly Color WoodLight = new Color(0.36f, 0.25f, 0.15f, 1f);
        static readonly Color Parchment = new Color(0.91f, 0.85f, 0.69f, 0.97f);
        static readonly Color ParchmentDark = new Color(0.82f, 0.72f, 0.50f, 1f);
        static readonly Color Ink = new Color(0.20f, 0.13f, 0.07f, 1f);
        static readonly Color Amber = new Color(0.62f, 0.38f, 0.10f, 1f);

        static Sprite box;
        static Font font;

        [MenuItem("World/Course/Rebuild GameUI Prefab")]
        public static void RebuildMenu() => Debug.Log("GameUI prefab: " + Build());

        [MenuItem("World/Course/Add GameUI To Scene")]
        public static void AddToScene()
        {
            if (Object.FindFirstObjectByType<GameUI>() != null) { Debug.Log("GameUI is already in the scene."); return; }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) { Build(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, "Add GameUI");
            EditorSceneManager.MarkSceneDirty(go.scene);
            Selection.activeGameObject = go;
            Debug.Log("GameUI added to '" + go.scene.name + "' (scene not saved).");
        }

        public static string Build()
        {
            box = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var root = new GameObject("GameUI", typeof(GameUI));

            // ---- HUD canvas (order 0) ----
            GameObject hud = NewCanvas("HUD", root.transform, 0, false);

            // Health bar, top-left
            GameObject health = Panel("HealthBar", hud.transform, Wood, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -40), new Vector2(440, 64));
            var healthGroup = health.AddComponent<CanvasGroup>(); healthGroup.blocksRaycasts = false; healthGroup.interactable = false;
            GameObject healthInner = Panel("Inner", health.transform, Parchment, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Vector2(6, 6), new Vector2(-6, -6));
            GameObject fillBack = Panel("FillBack", healthInner.transform, new Color(0.35f, 0.27f, 0.17f, 0.35f), Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Vector2(10, 12), new Vector2(-10, -12));
            GameObject fill = Panel("Fill", fillBack.transform, new Color(0.43f, 0.55f, 0.24f, 1f), Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            var fillImg = fill.GetComponent<Image>(); fillImg.type = Image.Type.Filled; fillImg.fillMethod = Image.FillMethod.Horizontal; fillImg.fillOrigin = 0; fillImg.fillAmount = 1f;
            Text hpLabel = Label("Label", fillBack.transform, "100 / 100", 24, FontStyle.Bold, Ink, TextAnchor.MiddleCenter);
            Stretch(hpLabel.rectTransform);

            // Context hint, lower centre
            GameObject hint = Panel("ContextHint", hud.transform, Wood, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 300), new Vector2(380, 64));
            var hintGroup = hint.AddComponent<CanvasGroup>(); hintGroup.blocksRaycasts = false; hintGroup.interactable = false;
            GameObject hintInner = Panel("Inner", hint.transform, Parchment, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Vector2(5, 5), new Vector2(-5, -5));
            Text hintText = Label("Text", hintInner.transform, "Space  Grab", 30, FontStyle.Bold, Ink, TextAnchor.MiddleCenter);
            Stretch(hintText.rectTransform);

            // Tutorial prompt, bottom centre
            GameObject tut = Panel("TutorialPrompt", hud.transform, Wood, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 70), new Vector2(980, 190));
            var tutGroup = tut.AddComponent<CanvasGroup>(); tutGroup.blocksRaycasts = false; tutGroup.interactable = false;
            GameObject tutInner = Panel("Inner", tut.transform, Parchment, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Vector2(7, 7), new Vector2(-7, -7));
            var vl = tutInner.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(36, 36, 18, 18); vl.spacing = 6; vl.childAlignment = TextAnchor.MiddleCenter;
            vl.childControlWidth = true; vl.childControlHeight = true; vl.childForceExpandWidth = true; vl.childForceExpandHeight = false;
            Text tutTitle = Label("Title", tutInner.transform, "Title", 34, FontStyle.Bold, Amber, TextAnchor.MiddleCenter);
            tutTitle.gameObject.AddComponent<LayoutElement>().minHeight = 44;
            Text tutBody = Label("Body", tutInner.transform, "Message", 30, FontStyle.Normal, Ink, TextAnchor.MiddleCenter);
            var bodyLe = tutBody.gameObject.AddComponent<LayoutElement>(); bodyLe.minHeight = 60; bodyLe.flexibleHeight = 1;

            // ---- Pause canvas (order 10) ----
            GameObject pause = NewCanvas("PauseMenu", root.transform, 10, true);
            var pauseGroup = pause.AddComponent<CanvasGroup>();
            GameObject dim = Panel("Dim", pause.transform, new Color(0.05f, 0.03f, 0.01f, 0.62f), Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            dim.GetComponent<Image>().raycastTarget = true;
            GameObject frame = Panel("Frame", pause.transform, Wood, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 600));
            GameObject inner = Panel("Inner", frame.transform, Parchment, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Vector2(10, 10), new Vector2(-10, -10));
            var pv = inner.AddComponent<VerticalLayoutGroup>();
            pv.padding = new RectOffset(60, 60, 44, 44); pv.spacing = 22; pv.childAlignment = TextAnchor.UpperCenter;
            pv.childControlWidth = true; pv.childControlHeight = true; pv.childForceExpandWidth = true; pv.childForceExpandHeight = false;
            Text title = Label("Title", inner.transform, "PAUSED", 56, FontStyle.Bold, Ink, TextAnchor.MiddleCenter);
            title.gameObject.AddComponent<LayoutElement>().minHeight = 90;
            Button resume = MenuButton("Resume", inner.transform, "Resume");
            Button restart = MenuButton("Restart", inner.transform, "Restart from checkpoint");
            Button quit = MenuButton("Quit", inner.transform, "Quit");

            // ---- wire the component ----
            var so = new SerializedObject(root.GetComponent<GameUI>());
            so.FindProperty("healthGroup").objectReferenceValue = healthGroup;
            so.FindProperty("healthFill").objectReferenceValue = fillImg;
            so.FindProperty("healthLabel").objectReferenceValue = hpLabel;
            so.FindProperty("hintGroup").objectReferenceValue = hintGroup;
            so.FindProperty("hintText").objectReferenceValue = hintText;
            so.FindProperty("tutorialGroup").objectReferenceValue = tutGroup;
            so.FindProperty("tutorialTitle").objectReferenceValue = tutTitle;
            so.FindProperty("tutorialBody").objectReferenceValue = tutBody;
            so.FindProperty("pauseCanvas").objectReferenceValue = pause.GetComponent<Canvas>();
            so.FindProperty("pauseGroup").objectReferenceValue = pauseGroup;
            so.FindProperty("resumeButton").objectReferenceValue = resume;
            so.FindProperty("restartButton").objectReferenceValue = restart;
            so.FindProperty("quitButton").objectReferenceValue = quit;
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/_Game/Prefabs/UI");
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return PrefabPath;
        }

        static GameObject NewCanvas(string name, Transform parent, int order, bool raycaster)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; s.referenceResolution = new Vector2(1920, 1080);
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; s.matchWidthOrHeight = 0.5f;
            if (raycaster) go.AddComponent<GraphicRaycaster>();
            return go;
        }

        static GameObject Panel(string name, Transform parent, Color colour, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
            => Panel(name, parent, colour, aMin, aMax, pivot, pos, size, Vector2.zero, Vector2.zero, false);

        static GameObject Panel(string name, Transform parent, Color colour, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size, Vector2 offMin, Vector2 offMax)
            => Panel(name, parent, colour, aMin, aMax, pivot, pos, size, offMin, offMax, true);

        static GameObject Panel(string name, Transform parent, Color colour, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size, Vector2 offMin, Vector2 offMax, bool stretched)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            if (stretched) { rt.offsetMin = offMin; rt.offsetMax = offMax; }
            else { rt.anchoredPosition = pos; rt.sizeDelta = size; }
            var img = go.GetComponent<Image>();
            img.sprite = box; img.type = Image.Type.Sliced; img.color = colour; img.raycastTarget = false;
            return go;
        }

        static Text Label(string name, Transform parent, string text, int size, FontStyle style, Color colour, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = font; t.text = text; t.fontSize = size; t.fontStyle = style; t.color = colour; t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.resizeTextForBestFit = true; t.resizeTextMinSize = Mathf.Max(14, size - 12); t.resizeTextMaxSize = size;
            t.raycastTarget = false;
            return t;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = new Vector2(8, 4); rt.offsetMax = new Vector2(-8, -4);
        }

        static Button MenuButton(string name, Transform parent, string text)
        {
            GameObject go = Panel(name, parent, ParchmentDark, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 84));
            var img = go.GetComponent<Image>(); img.raycastTarget = true;
            go.AddComponent<LayoutElement>().minHeight = 84;
            var b = go.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.normalColor = ParchmentDark; cb.highlightedColor = new Color(0.97f, 0.89f, 0.62f, 1f); cb.selectedColor = new Color(0.97f, 0.89f, 0.62f, 1f);
            cb.pressedColor = new Color(0.72f, 0.58f, 0.32f, 1f); cb.disabledColor = new Color(0.6f, 0.55f, 0.45f, 0.5f); cb.fadeDuration = 0.08f;
            b.colors = cb;
            Text t = Label("Text", go.transform, text, 34, FontStyle.Bold, Ink, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform);
            return b;
        }
    }
}
