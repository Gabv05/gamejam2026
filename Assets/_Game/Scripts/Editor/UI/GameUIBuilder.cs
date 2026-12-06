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

            // ---- Minimap and objective arrow (JAM-086) ----
            MinimapConfig mapConfig = EnsureMinimapConfig();
            Sprite sprDisc = MinimapSprite("UI_MapDisc", 256, (u, v) => (u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f) <= 0.25f);
            Sprite sprRing = MinimapSprite("UI_MapRing", 256, (u, v) => { float r2 = (u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f); return r2 <= 0.25f && r2 >= 0.2209f; });
            Sprite sprArrow = MinimapSprite("UI_Arrow", 64, (u, v) => { float a = Mathf.Abs(u - 0.5f); return v <= 0.95f && a <= 0.4f * (0.95f - v) / 0.85f + 0.0001f && v >= 0.1f + 0.2f * (1f - a / 0.4f); });
            Sprite sprDiamond = MinimapSprite("UI_Diamond", 64, (u, v) => Mathf.Abs(u - 0.5f) + Mathf.Abs(v - 0.5f) <= 0.45f);
            Color amber = new Color(0.98f, 0.74f, 0.2f, 1f);
            const float mapSize = 194f; // about 18 % of the 1080 reference height

            GameObject objLayer = new GameObject("ObjectiveLayer", typeof(RectTransform), typeof(CanvasGroup));
            objLayer.transform.SetParent(hud.transform, false);
            var olrt = (RectTransform)objLayer.transform; olrt.anchorMin = Vector2.zero; olrt.anchorMax = Vector2.one; olrt.offsetMin = olrt.offsetMax = Vector2.zero;
            objLayer.transform.SetSiblingIndex(0);
            var objGroup = objLayer.GetComponent<CanvasGroup>(); objGroup.blocksRaycasts = false; objGroup.interactable = false;
            RectTransform tMarker = Icon("TargetMarker", objLayer.transform, sprDiamond, amber, 34f);
            Text tDist = Label("Distance", tMarker, "0 m", 26, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            Place(tDist.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -34f), new Vector2(140, 34)); Outline(tDist);
            RectTransform eArrow = Icon("EdgeArrow", objLayer.transform, sprArrow, amber, 56f);
            Text eDist = Label("Distance", eArrow, "0 m", 26, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            Place(eDist.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -46f), new Vector2(140, 34)); Outline(eDist);
            tMarker.gameObject.SetActive(false); eArrow.gameObject.SetActive(false);

            GameObject mm = new GameObject("Minimap", typeof(RectTransform), typeof(CanvasGroup));
            mm.transform.SetParent(hud.transform, false);
            var mmrt = (RectTransform)mm.transform; mmrt.anchorMin = mmrt.anchorMax = mmrt.pivot = new Vector2(1, 1); mmrt.anchoredPosition = new Vector2(-40, -40); mmrt.sizeDelta = new Vector2(mapSize, mapSize + 44f);
            var mmGroup = mm.GetComponent<CanvasGroup>(); mmGroup.blocksRaycasts = false; mmGroup.interactable = false;
            var frame0 = new GameObject("Frame", typeof(RectTransform), typeof(Image), typeof(Mask));
            frame0.transform.SetParent(mm.transform, false);
            var frt = (RectTransform)frame0.transform; frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(1, 1); frt.anchoredPosition = Vector2.zero; frt.sizeDelta = new Vector2(mapSize, mapSize);
            var fimg = frame0.GetComponent<Image>(); fimg.sprite = sprDisc; fimg.color = new Color(0.10f, 0.09f, 0.06f, 0.88f); fimg.raycastTarget = false;
            frame0.GetComponent<Mask>().showMaskGraphic = true;
            var mapGo = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
            mapGo.transform.SetParent(frame0.transform, false);
            var mapRaw = mapGo.GetComponent<RawImage>(); mapRaw.raycastTarget = false; mapRaw.enabled = false;
            Place((RectTransform)mapGo.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(mapSize * 1.42f, mapSize * 1.42f));
            GameObject plate = new GameObject("Plate", typeof(RectTransform)); plate.transform.SetParent(frame0.transform, false);
            Stretch0((RectTransform)plate.transform);
            Text plateText = Label("Text", plate.transform, "Inside temple", 26, FontStyle.Bold, new Color(0.85f, 0.78f, 0.6f, 1f), TextAnchor.MiddleCenter);
            Stretch(plateText.rectTransform); plate.SetActive(false);
            Text north = Label("North", frame0.transform, "N", 26, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            Place(north.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34, 34)); Outline(north);
            RectTransform mapMarker = Icon("ObjectiveMarker", frame0.transform, sprDiamond, amber, 22f); mapMarker.gameObject.SetActive(false);
            Icon("PlayerArrow", frame0.transform, sprArrow, Color.white, 30f);
            var ringGo = new GameObject("Ring", typeof(RectTransform), typeof(Image)); ringGo.transform.SetParent(mm.transform, false);
            var rrt = (RectTransform)ringGo.transform; rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1, 1); rrt.anchoredPosition = Vector2.zero; rrt.sizeDelta = new Vector2(mapSize, mapSize);
            var ring = ringGo.GetComponent<Image>(); ring.sprite = sprRing; ring.color = WoodLight; ring.raycastTarget = false;
            Text objLabel = Label("ObjectiveLabel", mm.transform, "", 24, FontStyle.Bold, new Color(0.96f, 0.9f, 0.72f, 1f), TextAnchor.UpperCenter);
            var lrt = objLabel.rectTransform; lrt.anchorMin = lrt.anchorMax = new Vector2(1, 1); lrt.pivot = new Vector2(0.5f, 1f);
            lrt.anchoredPosition = new Vector2(-mapSize * 0.5f, -mapSize - 8f); lrt.sizeDelta = new Vector2(340, 34); Outline(objLabel);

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

            // ---- Ending canvas (order 20, JAM-082): same look as the pause menu, Play again + Quit ----
            GameObject ending = NewCanvas("EndingMenu", root.transform, 20, true);
            var endingGroup = ending.AddComponent<CanvasGroup>(); endingGroup.alpha = 0f; endingGroup.interactable = false; endingGroup.blocksRaycasts = false;
            GameObject endDim = Panel("Dim", ending.transform, new Color(0.04f, 0.03f, 0.02f, 0.94f), Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            endDim.GetComponent<Image>().raycastTarget = true;
            GameObject endFrame = Panel("Frame", ending.transform, Wood, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 560));
            GameObject endInner = Panel("Inner", endFrame.transform, Parchment, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Vector2(10, 10), new Vector2(-10, -10));
            var ev = endInner.AddComponent<VerticalLayoutGroup>();
            ev.padding = new RectOffset(60, 60, 44, 44); ev.spacing = 22; ev.childAlignment = TextAnchor.UpperCenter;
            ev.childControlWidth = true; ev.childControlHeight = true; ev.childForceExpandWidth = true; ev.childForceExpandHeight = false;
            Text endTitle = Label("Title", endInner.transform, "You escaped the valley", 52, FontStyle.Bold, Ink, TextAnchor.MiddleCenter);
            endTitle.gameObject.AddComponent<LayoutElement>().minHeight = 130;
            Text endTime = Label("RunTime", endInner.transform, "Run time  0:00", 34, FontStyle.Normal, Ink, TextAnchor.MiddleCenter);
            endTime.gameObject.AddComponent<LayoutElement>().minHeight = 60;
            Button playAgain = MenuButton("PlayAgain", endInner.transform, "Play again");
            Button endQuit = MenuButton("Quit", endInner.transform, "Quit");
            playAgain.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = endQuit, selectOnDown = endQuit };
            endQuit.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = playAgain, selectOnDown = playAgain };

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
            so.FindProperty("minimapConfig").objectReferenceValue = mapConfig;
            so.FindProperty("minimapGroup").objectReferenceValue = mmGroup;
            so.FindProperty("mapFrame").objectReferenceValue = frt;
            so.FindProperty("mapImage").objectReferenceValue = mapRaw;
            so.FindProperty("northMark").objectReferenceValue = north.rectTransform;
            so.FindProperty("mapObjectiveMarker").objectReferenceValue = mapMarker;
            so.FindProperty("mapPlate").objectReferenceValue = plate;
            so.FindProperty("mapPlateText").objectReferenceValue = plateText;
            so.FindProperty("objectiveLabel").objectReferenceValue = objLabel;
            so.FindProperty("objectiveLayerGroup").objectReferenceValue = objGroup;
            so.FindProperty("objectiveLayer").objectReferenceValue = olrt;
            so.FindProperty("targetMarker").objectReferenceValue = tMarker;
            so.FindProperty("targetMarkerDistance").objectReferenceValue = tDist;
            so.FindProperty("edgeArrow").objectReferenceValue = eArrow;
            so.FindProperty("edgeArrowDistance").objectReferenceValue = eDist;
            so.FindProperty("endingCanvas").objectReferenceValue = ending.GetComponent<Canvas>();
            so.FindProperty("endingGroup").objectReferenceValue = endingGroup;
            so.FindProperty("endingTitle").objectReferenceValue = endTitle;
            so.FindProperty("endingTimeText").objectReferenceValue = endTime;
            so.FindProperty("playAgainButton").objectReferenceValue = playAgain;
            so.FindProperty("endingQuitButton").objectReferenceValue = endQuit;
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/_Game/Prefabs/UI");
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return PrefabPath;
        }

        // ---- JAM-086 helpers ----

        public const string MinimapDir = "Assets/_Game/Art/UI/Minimap";

        public static MinimapConfig EnsureMinimapConfig()
        {
            string path = MinimapDir + "/MinimapConfig.asset";
            var cfg = AssetDatabase.LoadAssetAtPath<MinimapConfig>(path);
            if (cfg != null) return cfg;
            System.IO.Directory.CreateDirectory(MinimapDir);
            cfg = ScriptableObject.CreateInstance<MinimapConfig>();
            Terrain t = Terrain.activeTerrain;
            if (t != null)
            {
                Vector3 p = t.transform.position, sz = t.terrainData.size;
                cfg.worldMin = new Vector2(p.x, p.z); cfg.worldMax = new Vector2(p.x + sz.x, p.z + sz.z);
            }
            AssetDatabase.CreateAsset(cfg, path);
            return cfg;
        }

        /// <summary>Generates (once) a white anti-aliased mask sprite as a PNG so the prefab references a real asset.</summary>
        static Sprite MinimapSprite(string name, int size, System.Func<float, float, bool> inside)
        {
            string path = MinimapDir + "/" + name + ".png";
            if (AssetDatabase.LoadAssetAtPath<Sprite>(path) == null)
            {
                System.IO.Directory.CreateDirectory(MinimapDir);
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                const int n = 3;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int hit = 0;
                        for (int sy = 0; sy < n; sy++) for (int sx = 0; sx < n; sx++)
                            if (inside((x + (sx + 0.5f) / n) / size, (y + (sy + 0.5f) / n) / size)) hit++;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, hit / (float)(n * n)));
                    }
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
                imp.mipmapEnabled = false; imp.alphaIsTransparency = true; imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static RectTransform Icon(string name, Transform parent, Sprite sprite, Color colour, float size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>(); img.sprite = sprite; img.color = colour; img.raycastTarget = false;
            var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.anchoredPosition = Vector2.zero; rt.sizeDelta = new Vector2(size, size);
            return rt;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        static void Stretch0(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }

        static void Outline(Text t)
        {
            var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0f, 0f, 0f, 0.85f); o.effectDistance = new Vector2(1.5f, -1.5f);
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
