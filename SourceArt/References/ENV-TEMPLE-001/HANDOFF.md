# ENV-TEMPLE-001 Jungle Temple — modeller handoff (2026-12-05)

Owner: modeller (Opus). Human QA and acceptance: named teammate. Board item: JAM-003 (state for the coordinator to set).

## Skills and channels
- Read: find-skills, blender-to-unity, scenario-unity-pipeline-automation (+ scenario-unity-expert as background).
- Discovery (`npx skills find`): "blender uv baking", "blender modeling", "blender retopology" → only 1–14-install
  unvetted publishers; below the find-skills quality bar, nothing installed.
- Blender: MCP for Blender add-on 2.2, Blender 5.3.0 — all creation, measurement, bakes and renders.
- Unity: **blocked**. Editor 6000.6.12f1 is open on this project, but `unityMCP` (http://localhost:8080/mcp) refuses
  connections and the Coplay `unity-mcp` package is not in Packages/manifest.json (adding it is a shared-manifest
  change for the coordinator). glTFast is not installed → FBX path.

## Measured reference (contact sheet, 17.98 px/m)
| Part | Z (m) | Half-width (m) |
|---|---|---|
| Plinth | 0–0.33 / 0.33–0.64 | 7.39 / 7.50 |
| Tiers 1–6 tops | 1.78 2.89 3.95 5.00 6.12 7.23 | 7.27 6.53 5.78 5.03 4.29 3.54 (+0.08 cornice, 0.28 tall) |
| Podium | 7.23–7.73 | 2.60 |
| Shrine walls / cornice / roof | 7.73–9.56 / 9.56–10.51 / –10.78 | 2.20 cross plan (corner recess 1.66) / 2.34–2.40 / 2.00 |
| Stairs ×4 | 0–7.23, 28 steps, rise 0.258, run 0.161 | 4.0 wide incl. 0.78 balustrades; base 8.04 (treads) / 8.23 |

## Results
- Runtime mesh: **2,384 triangles, 1,217 vertices, 1 material**, one closed shell (0 non-manifold edges before the
  hidden underside was removed). Bounds 16.46 × 10.78 × 16.46 m, pivot at base centre.
- Silhouette IoU vs reference (final mesh): front 0.934, front-right 0.971, top 0.998. Before the walk-through edit:
  0.957 / 0.984 / 0.998 — the drop is the requested see-through passages.
- UV: one non-overlapping atlas, 80 % coverage, 135.5 px/m at 4096, 0.003 pack margin, 16 px bake margin.
- Textures: supplied sheet (TEX-TEMPLE-SHEET-001) mapped per face role on world-metre planar UVs with mirrored repeat,
  baked to BaseColor; Normal from sheet luminance bump; Roughness from moss mask (mean 0.825); AO geometric, 1 m rays
  (mean 0.67 on covered texels). Unity mask packs metal 0 / AO / smoothness.
- Walk-through: crossing N–S and E–W passages 1.6 m wide × 2.2 m clear at stair-top level (7.23 m), interior room
  2.8 × 2.8 m, ceiling 9.8 m. Sized for the project capsule (r 0.4, h 1.8, skin 0.08). Stair rise 0.258 m < 0.3 m step.

## Intentional deviations
- Shrine is now an open pavilion with doorways 1.6 × 2.2 m (reference door ≈ 1.17 × 1.33 m, solid interior).
- The 0.5 m podium step is removed inside the passages (step offset is 0.3 m).
- Carved shrine panels, corner columns and per-terrace balustrade blocks are texture-only; underside removed.
- Mirrored tile repeat produces a faint symmetric pattern on the roof top.

## Files
- Source: SourceArt/Blender/ENV_JungleTemple.blend (JT_Source parts, JT_Cutters, JT_Runtime/JT_Temple_LOD0,
  JT_Bake_* materials, text block JT_README with re-bake steps).
- Texture masters: SourceArt/Textures/JungleTemple/ (+ source/ sheet). Unit test cube: SourceArt/Exports/SM_UnitCube_1m.fbx.
- Runtime: Assets/_Game/Art/Models/JungleTemple/SM_JungleTemple.fbx; Assets/_Game/Art/Textures/JungleTemple/*.png.
- Unity tool: Assets/_Game/Scripts/Editor/JungleTempleAsset.cs (compiled clean offline against 6000.6.12f1 module
  assemblies; not yet run in the editor). Creates Assets/_Game/Art/Materials/M_JungleTemple.mat and
  Assets/_Game/Prefabs/Environment/PF_JungleTemple.prefab; writes unity_verify.json + unity_*.png here.
- Evidence: compare_ref_top_blender_bottom.png, silhouette_overlay_front_frontright_top.png,
  blender_eye_front.png, blender_eye_stairs.png, blender_walkthrough_solid.png.

## Next test
1. Focus the Unity editor (auto-run) or run Tools ▸ Jungle Temple ▸ Build Prefab and Verify. Check unity_verify.json:
   bounds ≈ 16.46 × 10.78 × 16.46, min Y 0, passage_z/x_clear true with control_wall_blocks true, URP Lit supported,
   normal map flagged; open unity_front/right/threequarter/gameplay_25m/passage_eye.png.
2. Level designer places PF_JungleTemple in Jungle_Map_Main (scene owner) and walks stairs + passages with the player.
3. Human tester: playtest climb and walk-through in a build; confirm rights for the texture sheet before publishing.
