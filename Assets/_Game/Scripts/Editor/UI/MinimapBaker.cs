using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-086: bakes the minimap texture. GameJam/UI/Bake Minimap renders one orthographic top-down capture of the rectangle stored on
    /// Assets/_Game/Art/UI/Minimap/MinimapConfig.asset (worldMin / worldMax) into Minimap.png next to it and assigns it to the config. Fog is
    /// switched off (legacy fog and the volumetric feature, by rendering as a Preview camera). Open the scene with its chunks loaded first.
    /// GameJam/UI/Use Terrain Rect For Minimap copies the active terrain's footprint into the config.
    /// </summary>
    public static class MinimapBaker
    {
        public const string PngPath = GameUIBuilder.MinimapDir + "/Minimap.png";

        [MenuItem("GameJam/UI/Bake Minimap")]
        public static void BakeMenu()
        {
            MinimapConfig cfg = GameUIBuilder.EnsureMinimapConfig();
            Debug.Log("Minimap baked: " + Bake(cfg, PngPath, true));
        }

        [MenuItem("GameJam/UI/Use Terrain Rect For Minimap")]
        public static void UseTerrainRect()
        {
            Terrain t = Terrain.activeTerrain;
            if (t == null) { Debug.LogWarning("No active terrain in the open scene."); return; }
            MinimapConfig cfg = GameUIBuilder.EnsureMinimapConfig();
            Vector3 p = t.transform.position, s = t.terrainData.size;
            cfg.worldMin = new Vector2(p.x, p.z); cfg.worldMax = new Vector2(p.x + s.x, p.z + s.z);
            EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssets();
            Debug.Log("Minimap rect = " + cfg.worldMin + " .. " + cfg.worldMax);
        }

        /// <summary>Renders the config's rectangle to a PNG. When assign is true the PNG is imported and set as the config texture. Returns "path WxH".</summary>
        public static string Bake(MinimapConfig cfg, string assetOrFilePath, bool assign)
        {
            Vector2 size = cfg.Size;
            int w = Mathf.Clamp(cfg.bakeResolution, 256, 4096);
            int h = Mathf.Max(64, Mathf.RoundToInt(w * size.y / size.x));
            float top = 500f;
            Terrain t = Terrain.activeTerrain;
            if (t != null) top = t.transform.position.y + t.terrainData.size.y + 120f;

            var go = new GameObject("__MinimapBakeCam") { hideFlags = HideFlags.HideAndDontSave };
            RenderTexture rt = null; Texture2D tex = null;
            bool fog = RenderSettings.fog;
            try
            {
                var cam = go.AddComponent<Camera>();
                var extra = cam.GetUniversalAdditionalCameraData();
                extra.volumeLayerMask = 0;           // no volumes: the volumetric fog stays at its (inactive) defaults
                extra.renderPostProcessing = false;
                cam.orthographic = true; cam.orthographicSize = size.y * 0.5f;
                cam.transform.position = new Vector3((cfg.worldMin.x + cfg.worldMax.x) * 0.5f, top, (cfg.worldMin.y + cfg.worldMax.y) * 0.5f);
                cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // up = +Z (north), right = +X
                cam.nearClipPlane = 1f; cam.farClipPlane = top + 200f;
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.08f, 0.1f, 0.07f, 1f);
                RenderSettings.fog = false;
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt; cam.aspect = w / (float)h;
                cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                string full = assetOrFilePath.StartsWith("Assets/") ? Path.Combine(Directory.GetCurrentDirectory(), assetOrFilePath) : assetOrFilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null;
                RenderSettings.fog = fog;
                Object.DestroyImmediate(go); // the camera first: it still points at the render texture
                if (rt != null) Object.DestroyImmediate(rt);
                if (tex != null) Object.DestroyImmediate(tex);
            }
            if (assign && assetOrFilePath.StartsWith("Assets/"))
            {
                AssetDatabase.ImportAsset(assetOrFilePath, ImportAssetOptions.ForceUpdate);
                var imp = (TextureImporter)AssetImporter.GetAtPath(assetOrFilePath);
                imp.textureType = TextureImporterType.Default; imp.mipmapEnabled = false; imp.wrapMode = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Bilinear; imp.maxTextureSize = 4096; imp.npotScale = TextureImporterNPOTScale.None;
                imp.SaveAndReimport();
                cfg.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetOrFilePath);
                EditorUtility.SetDirty(cfg); AssetDatabase.SaveAssets();
            }
            return assetOrFilePath + " " + w + "x" + h;
        }
    }
}
