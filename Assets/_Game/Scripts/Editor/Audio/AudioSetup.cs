using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace GameJam.Editor
{
    /// <summary>
    /// JAM-040 audio setup menus (all re-runnable): import settings, GameMixer, cue assets, Player.prefab wiring, JungleAmbience prefab.
    /// Order for a fresh project: "Run All" (or each item top to bottom).
    /// </summary>
    public static class AudioSetup
    {
        public const string VoDir = "Assets/_Game/Audio/VO";
        public const string SfxDir = "Assets/_Game/Audio/SFX";
        public const string ConfigDir = "Assets/_Game/Audio/Config";
        public const string MixerPath = "Assets/_Game/Audio/GameMixer.mixer";
        public const string CuesPath = ConfigDir + "/PlayerAudioCues.asset";
        public const string PlayerPrefabPath = "Assets/_Game/Prefabs/Player.prefab";
        public const string AmbiencePrefabPath = "Assets/_Game/Prefabs/Audio/JungleAmbience.prefab";
        const string AmbienceClip = SfxDir + "/ambience/SFX_AMB_CANOPY_01.wav";

        [MenuItem("GameJam/Audio/Run All Setup")]
        public static void RunAll()
        {
            ApplyImportSettings();
            BuildMixer();
            BuildCues();
            WirePlayerPrefab();
            BuildAmbiencePrefab();
        }

        // ---------------------------------------------------------------------------------------------
        // 1. Import settings
        // ---------------------------------------------------------------------------------------------

        static readonly string[] LoopNames = { "SFX_ROPE_CREAK_01", "SFX_WALLRUN_01" };

        [MenuItem("GameJam/Audio/Apply Import Settings")]
        public static void ApplyImportSettings()
        {
            int changed = 0, total = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_Game/Audio" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.StartsWith(VoDir, StringComparison.Ordinal) && !path.StartsWith(SfxDir, StringComparison.Ordinal)) continue;
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;
                total++;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                string name = Path.GetFileNameWithoutExtension(path);
                bool ambience = path.Contains("/ambience/");
                bool loop = Array.IndexOf(LoopNames, name) >= 0;
                bool shortOneShot = !ambience && !loop;

                var s = importer.defaultSampleSettings;
                if (ambience)
                {
                    s.loadType = AudioClipLoadType.Streaming;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.7f;
                }
                else if (loop)
                {
                    s.loadType = AudioClipLoadType.CompressedInMemory;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.7f;
                }
                else
                {
                    s.loadType = AudioClipLoadType.DecompressOnLoad;
                    bool underOneSecond = clip != null && clip.length < 1f;
                    s.compressionFormat = underOneSecond ? AudioCompressionFormat.PCM : AudioCompressionFormat.Vorbis;
                    s.quality = 0.7f;
                }
                s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;

                s.preloadAudioData = shortOneShot || loop;
                bool mono = !ambience; // ambience stays stereo
                bool dirty = importer.forceToMono != mono || importer.loadInBackground || !SameSettings(importer.defaultSampleSettings, s);
                if (!dirty) continue;
                importer.forceToMono = mono;
                importer.loadInBackground = false;
                importer.defaultSampleSettings = s;
                importer.SaveAndReimport();
                changed++;
            }
            Debug.Log($"[AudioSetup] Import settings: {changed} of {total} clips updated (one-shots mono/Decompress On Load, loops Compressed In Memory, ambience Streaming stereo).");
        }

        static bool SameSettings(AudioImporterSampleSettings a, AudioImporterSampleSettings b) =>
            a.loadType == b.loadType && a.compressionFormat == b.compressionFormat && Mathf.Approximately(a.quality, b.quality)
            && a.sampleRateSetting == b.sampleRateSetting && a.preloadAudioData == b.preloadAudioData;

        // ---------------------------------------------------------------------------------------------
        // 2. Mixer (the group tree and exposed volume parameters have no public API: reflection on UnityEditor.Audio)
        // ---------------------------------------------------------------------------------------------

        static readonly string[] GroupPaths = { "Master/Music", "Master/SFX", "Master/SFX/Ambience", "Master/SFX/Footsteps", "Master/Voice" };

        [MenuItem("GameJam/Audio/Build Mixer")]
        public static void BuildMixer()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (existing != null && MixerComplete(existing))
            {
                Debug.Log("[AudioSetup] GameMixer already complete.");
                return;
            }
            if (existing != null)
            {
                Debug.LogWarning("[AudioSetup] GameMixer exists but is incomplete; deleting and rebuilding (it holds no hand edits we know of).");
                AssetDatabase.DeleteAsset(MixerPath);
            }
            try
            {
                CreateMixerByReflection();
            }
            catch (Exception e)
            {
                AssetDatabase.DeleteAsset(MixerPath); // never leave a half-built mixer that a re-run would accept
                Debug.LogError("[AudioSetup] Could not build GameMixer by script (" + e.GetType().Name + ": " + e.Message + "). Manual fallback: Window > Audio > Audio Mixer > + Mixers > create " +
                               MixerPath + ", add groups Music, SFX (children Ambience, Footsteps), Voice under Master, then right-click each group's Volume > Expose and rename to " +
                               "MasterVolume, MusicVolume, SFXVolume, VoiceVolume, AmbienceVolume, FootstepsVolume. Then re-run the Build Cues menu.");
                return;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (mixer != null) foreach (string p in GameAudio.AllParams) if (!mixer.GetFloat(p, out _)) Debug.LogWarning("[AudioSetup] Exposed parameter not readable (may be normal outside Play mode): " + p);
            Debug.Log(mixer != null && MixerComplete(mixer) ? "[AudioSetup] GameMixer built: Master > Music, SFX (> Ambience, Footsteps), Voice; exposed MasterVolume, MusicVolume, SFXVolume, VoiceVolume, AmbienceVolume, FootstepsVolume."
                                                              : "[AudioSetup] GameMixer built but a group or exposed parameter is missing; open it in the Audio Mixer window.");
        }

        static bool MixerComplete(AudioMixer mixer)
        {
            foreach (string g in GroupPaths) if (mixer.FindMatchingGroups(g).Length != 1) return false;
            return true; // exposed parameters are verified after a build only (GetFloat is unreliable outside Play mode, so it never triggers a rebuild)
        }

        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        static void CreateMixerByReflection()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MixerPath));
            Type ctrlT = Type.GetType("UnityEditor.Audio.AudioMixerController, UnityEditor.CoreModule", true);
            Type groupT = Type.GetType("UnityEditor.Audio.AudioMixerGroupController, UnityEditor.CoreModule", true);
            Type pathT = Type.GetType("UnityEditor.Audio.AudioGroupParameterPath, UnityEditor.CoreModule", true);
            Type exposedT = Type.GetType("UnityEditor.Audio.ExposedAudioParameter, UnityEditor.CoreModule", true);

            object ctrl = ctrlT.GetMethod("CreateMixerControllerAtPath", All).Invoke(null, new object[] { MixerPath });
            if (ctrl == null || AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath) == null) throw new InvalidOperationException("CreateMixerControllerAtPath produced no asset");

            object master = ctrlT.GetProperty("masterGroup", All).GetValue(ctrl);
            MethodInfo newGroup = ctrlT.GetMethod("CreateNewGroup", All);
            MethodInfo addChild = ctrlT.GetMethod("AddChildToParent", All);
            object music = NewGroup(newGroup, addChild, ctrl, "Music", master);
            object sfx = NewGroup(newGroup, addChild, ctrl, "SFX", master);
            object ambience = NewGroup(newGroup, addChild, ctrl, "Ambience", sfx);
            object footsteps = NewGroup(newGroup, addChild, ctrl, "Footsteps", sfx);
            object voice = NewGroup(newGroup, addChild, ctrl, "Voice", master);

            Expose(ctrlT, groupT, pathT, exposedT, ctrl, master, GameAudio.Master);
            Expose(ctrlT, groupT, pathT, exposedT, ctrl, music, GameAudio.Music);
            Expose(ctrlT, groupT, pathT, exposedT, ctrl, sfx, GameAudio.Sfx);
            Expose(ctrlT, groupT, pathT, exposedT, ctrl, voice, GameAudio.Voice);
            Expose(ctrlT, groupT, pathT, exposedT, ctrl, ambience, GameAudio.Ambience);
            Expose(ctrlT, groupT, pathT, exposedT, ctrl, footsteps, GameAudio.Footsteps);
            EditorUtility.SetDirty((UnityEngine.Object)ctrl);
        }

        static object NewGroup(MethodInfo create, MethodInfo addChild, object ctrl, string name, object parent)
        {
            object g = create.Invoke(ctrl, new object[] { name, false });
            addChild.Invoke(ctrl, new object[] { g, parent });
            return g;
        }

        static void Expose(Type ctrlT, Type groupT, Type pathT, Type exposedT, object ctrl, object group, string paramName)
        {
            object guid = groupT.GetMethod("GetGUIDForVolume", All).Invoke(group, null);
            object path = Activator.CreateInstance(pathT, All, null, new object[] { group, guid }, null);
            ctrlT.GetMethod("AddExposedParameter", All).Invoke(ctrl, new object[] { path });

            PropertyInfo prop = ctrlT.GetProperty("exposedParameters", All);
            Array arr = (Array)prop.GetValue(ctrl);
            FieldInfo guidF = exposedT.GetField("guid", All), nameF = exposedT.GetField("name", All);
            for (int i = 0; i < arr.Length; i++)
            {
                object elem = arr.GetValue(i);
                if (!guidF.GetValue(elem).Equals(guid)) continue;
                nameF.SetValue(elem, paramName);
                arr.SetValue(elem, i);
                prop.SetValue(ctrl, arr);
                return;
            }
            throw new InvalidOperationException("exposed parameter for group not found: " + paramName);
        }

        // ---------------------------------------------------------------------------------------------
        // 3. Cues
        // ---------------------------------------------------------------------------------------------

        enum G { Sfx, Footsteps, Voice }

        sealed class CueDef
        {
            public string field, asset; public string[] clips; public G group;
            public float vMin = 0.85f, vMax = 1f, pMin = 0.97f, pMax = 1.03f, cooldown = 0.3f, chance = 1f;
            public int priority = 128, voicePriority; public bool loop, voice;
        }

        static CueDef Sfx(string field, string asset, float cooldown, params string[] clips) => new CueDef { field = field, asset = asset, clips = clips, cooldown = cooldown, group = G.Sfx };
        static CueDef Vo(string field, string asset, float cooldown, int voicePriority, params string[] clips) =>
            new CueDef { field = field, asset = asset, clips = clips, cooldown = cooldown, group = G.Voice, voice = true, voicePriority = voicePriority, vMin = 0.9f, vMax = 1f, pMin = 0.98f, pMax = 1.02f, priority = 32 };

        static List<CueDef> Defs()
        {
            string V(string n) => VoDir + "/VO_" + n + ".wav";
            string S(string cat, string n) => SfxDir + "/" + cat + "/SFX_" + n + ".wav";
            var d = new List<CueDef>
            {
                Vo("jumpVO", "VO_Jump", 0.5f, 0, V("JUMP_01"), V("JUMP_02")),
                Vo("hardLandVO", "VO_HardLand", 0.6f, 1, V("HARDLAND_01")),
                Vo("ledgeGrabVO", "VO_LedgeGrab", 0.6f, 0, V("LEDGEGRAB_01")),
                Vo("climbUpVO", "VO_ClimbUp", 0.6f, 0, V("CLIMBUP_01")),
                Vo("edgeCatchVO", "VO_EdgeCatch", 1f, 1, V("EDGECATCH_01")),
                // ropeReleaseVO intentionally unset: "Whoo!" (VO_ROPEREL_01) rejected by Lewis 2026-12-06 (JAM-063); the clip file and Cue_VO_RopeRelease stay, SFX_ROPE_RELEASE still plays.
                Vo("wallJumpVO", "VO_WallJump", 0.5f, 0, V("WALLJUMP_01")),
                Vo("atk1VO", "VO_Atk1", 0.15f, 0, V("ATK1_01")),
                Vo("atk2VO", "VO_Atk2", 0.15f, 0, V("ATK2_01")),
                // atk3VO intentionally unset: VO_ATK3_01 rejected by Lewis 2026-12-06 (JAM-046); step 3 plays only the heavy whoosh.
                Vo("barkVO", "VO_Bark", 4f, 1, V("BARK_01"), V("BARK_02")),
                Vo("hurtLightVO", "VO_HurtLight", 0.6f, 2, V("HURT_01")),
                Vo("hurtHeavyVO", "VO_HurtHeavy", 0.6f, 2, V("HURT_02")),
                Vo("deathVO", "VO_Death", 1f, 3, V("DEATH_01")),
                Vo("respawnVO", "VO_Respawn", 1f, 3, V("RESPAWN_01")),
                Vo("fallVO", "VO_Fall", 30f, 2, V("FALL_01"), V("FALL_02")),

                Sfx("landLight", "SFX_LandLight", 0.3f, S("move", "LAND_LIGHT_01")),
                Sfx("landHeavy", "SFX_LandHeavy", 0.4f, S("move", "LAND_HEAVY_01")),
                Sfx("roll", "SFX_Roll", 0.5f, S("move", "ROLL_01")),
                Sfx("vault", "SFX_Vault", 0.3f, S("move", "VAULT_02")),
                Sfx("wallRunLoop", "SFX_WallRunLoop", 0f, S("move", "WALLRUN_01")),
                Sfx("wallJump", "SFX_WallJump", 0.3f, S("move", "WALLJUMP_01")),
                Sfx("crumble", "SFX_Crumble", 0.4f, S("rock", "ROCK_CRUMBLE_01"), S("rock", "ROCK_CRUMBLE_02")),
                Sfx("scrape", "SFX_RockScrape", 0.9f, S("rock", "ROCK_SCRAPE_01")),
                Sfx("climbPullup", "SFX_ClimbPullup", 0.5f, S("climb", "CLIMB_PULLUP_01")),
                Sfx("ropeGrab", "SFX_RopeGrab", 0.4f, S("rope", "ROPE_GRAB_01")),
                Sfx("ropeCreakLoop", "SFX_RopeCreakLoop", 0f, S("rope", "ROPE_CREAK_01")),
                Sfx("ropeSwingPass", "SFX_RopeSwingPass", 1f, S("rope", "ROPE_SWING_02")),
                Sfx("ropeRelease", "SFX_RopeRelease", 0.4f, S("rope", "ROPE_RELEASE_01")),
                Sfx("swingLight", "SFX_SwingLight", 0.12f, S("knife", "KNIFE_SWING_01")),
                Sfx("swingHeavy", "SFX_SwingHeavy", 0.12f, S("knife", "KNIFE_SWING_03")),
                Sfx("impactFlesh", "SFX_ImpactFlesh", 0.15f, S("knife", "KNIFE_FLESH_03")),
                Sfx("impactStone", "SFX_ImpactStone", 0.2f, S("knife", "KNIFE_STONE_01")),
                Sfx("deathSfx", "SFX_PlayerDeath", 1f, S("player", "PLAYER_DEATH_01")),
                Sfx("respawnSfx", "SFX_PlayerRespawn", 1f, S("player", "PLAYER_RESPAWN_01")),
            };
            var dirt = Sfx("stepDirt", "SFX_StepDirt", 0.12f, S("footstep", "STEP_DIRT_01"), S("footstep", "STEP_DIRT_02"));
            var stone = Sfx("stepStone", "SFX_StepStone", 0.12f, S("footstep", "STEP_STONE_01"));
            foreach (var f in new[] { dirt, stone }) { f.group = G.Footsteps; f.vMin = 0.8f; f.vMax = 1f; f.pMin = 0.92f; f.pMax = 1.08f; f.priority = 160; }
            d.Add(dirt); d.Add(stone);
            foreach (var l in d) if (l.field == "wallRunLoop" || l.field == "ropeCreakLoop") { l.loop = true; l.vMin = l.vMax = 0.7f; }
            foreach (var l in d) if (l.field == "swingLight") { l.pMin = 0.92f; l.pMax = 1.1f; }
            foreach (var l in d) if (l.field == "crumble") { l.vMin = 0.6f; l.vMax = 0.8f; }
            return d;
        }

        static AudioMixerGroup GroupFor(AudioMixer mixer, G g)
        {
            string path = g == G.Voice ? "Master/Voice" : g == G.Footsteps ? "Master/SFX/Footsteps" : "Master/SFX";
            if (mixer == null) return null;
            var found = mixer.FindMatchingGroups(path);
            return found.Length > 0 ? found[0] : null;
        }

        [MenuItem("GameJam/Audio/Build Cues")]
        public static void BuildCues()
        {
            Directory.CreateDirectory(ConfigDir);
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (mixer == null) Debug.LogWarning("[AudioSetup] GameMixer not found; cues are built without a mixer group. Run Build Mixer, then Build Cues again.");
            var set = AssetDatabase.LoadAssetAtPath<PlayerAudioCues>(CuesPath);
            if (set == null) { set = ScriptableObject.CreateInstance<PlayerAudioCues>(); AssetDatabase.CreateAsset(set, CuesPath); }

            int missingClips = 0;
            foreach (CueDef def in Defs())
            {
                string assetPath = ConfigDir + "/Cue_" + def.asset + ".asset";
                var cue = AssetDatabase.LoadAssetAtPath<SoundCue>(assetPath);
                if (cue == null) { cue = ScriptableObject.CreateInstance<SoundCue>(); AssetDatabase.CreateAsset(cue, assetPath); }

                var clips = new List<AudioClip>();
                foreach (string p in def.clips)
                {
                    var c = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                    if (c == null) { missingClips++; Debug.LogWarning("[AudioSetup] Clip not found: " + p); } else clips.Add(c);
                }
                cue.clips = clips.ToArray();
                cue.volume = new Vector2(def.vMin, def.vMax);
                cue.pitch = new Vector2(def.pMin, def.pMax);
                cue.cooldown = def.cooldown;
                cue.playChance = def.chance;
                cue.group = GroupFor(mixer, def.group);
                cue.spatialBlend = 0f;
                cue.priority = def.priority;
                cue.loop = def.loop;
                cue.isVoice = def.voice;
                cue.voicePriority = def.voicePriority;
                EditorUtility.SetDirty(cue);

                FieldInfo f = typeof(PlayerAudioCues).GetField(def.field);
                if (f == null) { Debug.LogError("[AudioSetup] PlayerAudioCues has no field " + def.field); continue; }
                f.SetValue(set, cue);
            }
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AudioSetup] Cues built under {ConfigDir} ({Defs().Count} cues, {missingClips} missing clips).");
        }

        // ---------------------------------------------------------------------------------------------
        // 4. Player.prefab
        // ---------------------------------------------------------------------------------------------

        [MenuItem("GameJam/Audio/Add PlayerAudio To Player Prefab")]
        public static void WirePlayerPrefab()
        {
            var set = AssetDatabase.LoadAssetAtPath<PlayerAudioCues>(CuesPath);
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (set == null) { Debug.LogError("[AudioSetup] Cues asset missing; run Build Cues first."); return; }
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var audio = root.GetComponent<PlayerAudio>();
                if (audio == null) audio = root.AddComponent<PlayerAudio>();
                var so = new SerializedObject(audio);
                so.FindProperty("cues").objectReferenceValue = set;
                so.FindProperty("mixer").objectReferenceValue = mixer;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                Debug.Log("[AudioSetup] PlayerAudio wired on " + PlayerPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // ---------------------------------------------------------------------------------------------
        // 5. Ambience prefab
        // ---------------------------------------------------------------------------------------------

        [MenuItem("GameJam/Audio/Build Ambience Prefab")]
        public static void BuildAmbiencePrefab()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AmbiencePrefabPath));
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AmbienceClip);
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if (clip == null) { Debug.LogError("[AudioSetup] Ambience clip missing: " + AmbienceClip); return; }
            var go = new GameObject("JungleAmbience");
            try
            {
                var src = go.AddComponent<AudioSource>();
                src.clip = clip;
                src.loop = true;
                src.playOnAwake = false; // AmbienceBed starts and fades it in
                src.spatialBlend = 0f;
                src.volume = 0.5f;
                src.priority = 64;
                if (mixer != null) { var g = mixer.FindMatchingGroups("Master/SFX/Ambience"); if (g.Length > 0) src.outputAudioMixerGroup = g[0]; }
                go.AddComponent<AmbienceBed>();
                PrefabUtility.SaveAsPrefabAsset(go, AmbiencePrefabPath);
                Debug.Log("[AudioSetup] Ambience prefab saved: " + AmbiencePrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
