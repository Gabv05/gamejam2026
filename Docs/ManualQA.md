# Human playtest record
Build/commit, platform, hardware, resolution, input, tester and date:

| Scenario | Expected | Observed | Evidence | Pass / fail |
|---|---|---|---|---|
| Clean boot through first action | A new player understands the first interaction | | | |
| Complete a loop then retry | Results, controls and state reset correctly | | | |
| Fail or interrupt an action | Recovery is clear and progression remains possible | | | |
| Pause, focus loss and settings | Input and audio resume correctly | | | |
| Busy gameplay | Important cues remain readable at target frame rate | | | |
| Voices muted | Subtitles communicate the same gameplay information | | | |

Record severity, reproducible steps, owner and retest build for each bug. Only a named human records a pass.

## Movement feel pass (JAM-015, JAM-016, JAM-017)

Build/commit, editor version, input device, tester and date for this pass:

- Build/commit: ______ (working tree based on 8a3e5fe with uncommitted changes; record the build ID)
- Editor version: 6000.6.12f1 (from ProjectSettings/ProjectVersion.txt)
- Input device: ______
- Tester: ______
- Date: ______

Scene: `Assets/_Game/Scenes/CharacterTest.unity`. Course: free-standing pillar 2.6 m at x -30, z -28; wide wall at z -36 with an inside corner at x -23; drop platforms 4 m and 8 m; vault row at z 30.

Controls: WASD moves relative to the character. While hanging, A/D shimmy along the ledge, W pulls up and S lets go; the camera does not matter while hanging. Space jumps. Shift sprints. Left Ctrl slow walks.

| Scenario | Expected | Observed | Evidence | Pass / fail |
|---|---|---|---|---|
| 1) Chained running jumps on flat ground | Each jump lands and jumps again at once; no Land pose plays between jumps; no wait on landing | | | |
| 2) Drop of about 2 m | Land pose plays on landing; jump is blocked for about 0.6 s; a Space press inside that window is ignored; jump works again after it | | | |
| 3) Drop of 3 m or more | Character rolls toward camera forward and keeps momentum; Space jump works straight after the roll | | | |
| 4) Standing on a platform edge with feet half off | Character stays in idle; Grounded does not flicker; no Fall pose flashes | | | |
| 5) Walk off an edge, press Space once feet are clearly in the air | No jump occurs; character falls | | | |
| 6) Run along and off edges of blocks, steps and the pillar | No bounce and no upward pop at any edge | | | |
| 7) Jump from one ledge toward a higher ledge and fall short so the chest is at the ledge top | Character grabs and hangs; W pulls up onto the ledge | | | |
| 8) Fall short of a low ledge (0.5 to 1.5 m) | Hops up onto the ledge only when pushing toward it; no hop when walking off or jumping straight up | | | |
| 9) Repeatedly jump at a tall wall | Character never climbs the wall; no wall kick or repeated climb | | | |
| 10) Hang and shimmy with A/D, camera turned to look the opposite way and side-on | A moves left and D moves right relative to the character at every camera angle | | | |
| 11) Shimmy round the 4 outside corners of the pillar | Shimmy continues round each outside corner without stopping or snapping off | | | |
| 12) Inside corner at x -23 of the wide wall | Shimmy turns the inside corner without getting stuck or dropping | | | |
| 13) Shimmy on a ledge grabbed from a near miss (low grab) | A/D shimmy works on the low grab | | | |
| 14) Regression: ledge climb from a normal jump, vault of a 0.9 m box, roll from the 8 m platform | Ledge climb completes with W; the 0.9 m box vaults; the 8 m drop rolls toward camera forward | | | |
| 15) Console during all of the above | No errors in the console for scenarios 1 to 14; log any warnings in Observed | | | |

Bug report template: severity (crash, blocker, major, minor, cosmetic) | repro steps (numbered, from a fresh Play) | ticket ID (JAM-015, JAM-016 or JAM-017) | build/commit | scenario number | screenshot or recording.

Known gaps for the tester (not bugs):

- Wall climb was removed on purpose (JAM-016); repeated jumps at a wall should not climb it.
- The wall-kick animation never existed.
- The hop onto a low ledge uses the Jump pose.
- Tuning values live in `PlayerMovementConfig.asset`: landImpactSpeedThreshold 11.5, jumpCooldownAfterLand 0.6, groundLossGrace 0.05, coyoteTime 0.08, groundProbeDistance 0.10. Ledge values are inspector fields on `PlayerLedgeClimb`.

Agent Play-mode runs are not acceptance. Only a named human records a pass in the table above.


## Build check 2026-12-05 evening (JAM-025, 026, 027, 029)

Target: under 20 minutes. Play each scenario from a fresh Play. Only a named human records Pass or Fail.

- Build/commit: ______
- Input device: keyboard
- Tester: ______
- Date: ______

Keys: WASD moves relative to the character. Space jumps (and releases a rope with a backflip). Shift sprints. Ctrl walks. While hanging, A/D shimmy, W climbs and S lets go. Rope pump uses W.

Note: this round's agents ran only smoke tests. These checks are the human acceptance checks. Wall-run and edge-catch locations depend on the test geometry the scripter reports; where unknown, the location reads "location: see scripter notes". The Board still lists the JAM-027 wall run and JAM-029 edge catch as drafted and not yet applied. If a feature is missing from the build, write "feature not in build" under Observed and do not tick Pass or Fail.

### 1. Roll from a 3.2 m drop or higher
- Scene: `Assets/_Game/Scenes/CharacterTest.unity`; location: the 4 m or 8 m platform.
- Steps: stand on the 4 m platform edge, hold W and press Space to jump off, then land.
- Expected: the legs stay together with no knee flip; the character rolls toward camera forward and carries into the run if W is held.
- Observed: ______
- Severity (S1 crash / S2 can't continue / S3 looks or feels wrong / S4 minor): ______
- [ ] Pass [ ] Fail

### 2. 2 m drop: Land pose, then a short pause before jumping again
- Scene: `Assets/_Game/Scenes/CharacterTest.unity`; location: a 2 m ledge.
- Steps: hold W and press Space to jump off the 2 m ledge. Press Space again straight after landing. Then wait about one second and press Space again.
- Expected: the Land pose plays on landing. The early Space press is ignored for about 0.6 s. The later Space press jumps.
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

### 3. Rope grab in RopeDev
- Scene: `Assets/_Game/Scenes/RopeDev.unity`; location: the rope at z = 20.
- Steps: run at the rope and hold Space as you reach it.
- Expected: the hands stay on the rope and the rope ends at the hands. It does not run past them or stop short.
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

### 4. Rope pump, backflip release and chain
- Scene: `Assets/_Game/Scenes/RopeDev.unity`; ropes at z = 20, 26 and 32.
- Steps: grab the rope at z = 20. Hold W to pump. Tap Space to release into a backflip. Catch the rope at z = 26, then the rope at z = 32.
- Expected: pumping builds swing. The tap releases into a backflip that finishes before the next reach. Each next rope is caught, and the hands stay on the rope.
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

### 5. Hat brim and upper arm in swing pose (note only)
- Scene: `Assets/_Game/Scenes/RopeDev.unity`; location: any rope.
- Steps: pump the rope with W and watch the hat brim and upper arm at the top of the swing.
- Expected: no visible clipping. If you see any, note where and when.
- Observed: ______
- Severity: S3 or S4 only. If anything worse, record it under item 12 with S1 or S2.
- [ ] Pass [ ] Fail

### 6. Edge catch: slow walk off a 2 m+ edge
- Scene: `Assets/_Game/Scenes/CharacterTest.unity`; location: see scripter notes.
- Steps: hold Ctrl and walk slowly off a ledge at least 2 m high. When the character hangs, press W to climb, then A and D to shimmy, and S to let go.
- Expected: the character turns to face the wall and grabs the ledge it just left, with no snap or pop. W climbs up. A and D shimmy along the ledge. S lets go.
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

### 7. Edge catch must NOT happen
- Scene: `Assets/_Game/Scenes/CharacterTest.unity`; location: see scripter notes.
- Steps and expected for each sub-check:
  - a) Hold Ctrl and walk off a step under 2 m high. Expected: the character steps down normally and does not grab. [ ] OK
  - b) Hold Shift and sprint off a 2 m+ edge. Expected: no grab; the character leaps and falls. [ ] OK
  - c) Hold W and press Space to jump off a 2 m+ edge. Expected: no grab; the character falls. [ ] OK
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail (pass only if a, b and c are all OK)

### 8. Wall run along a wall at a shallow angle
- Scene: `Assets/_Game/Scenes/CharacterTest.unity`; location: see scripter notes.
- Steps: hold Shift and W, sprint toward a wall at a shallow angle, and press Space to jump so you run alongside it with W held.
- Expected: the character runs along the wall for about 1 second with its feet on the wall, then falls naturally. No leg spasm.
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

### 9. Wall jump and chaining between facing walls
- Scene: `Assets/_Game/Scenes/CharacterTest.unity`; location: see scripter notes (two facing walls).
- Steps: during a wall run, tap Space to kick away from the wall. Chain runs between the two facing walls. Try to keep climbing the same wall.
- Expected: the kick sends the character away from the wall, diagonally forward and up. Chaining between facing walls works. The same wall cannot be climbed forever.
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

### 10. Wall run must NOT start
- Scene: `Assets/_Game/Scenes/CharacterTest.unity`; location: see scripter notes.
- Steps and expected for each sub-check:
  - a) Sprint (Shift and W) straight into a wall. Expected: no wall run. The character stops or grabs a ledge. [ ] OK
  - b) Stand next to a wall without moving and hold W. Expected: no wall run. [ ] OK
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail (pass only if a and b are both OK)

### 11. Wall run, then ledge grab or rope catch
- Scene: `Assets/_Game/Scenes/CharacterTest.unity` (ledge) or `Assets/_Game/Scenes/RopeDev.unity` (rope); location: see scripter notes.
- Steps: finish a wall run, then reach a ledge and grab it, or reach a rope and catch it.
- Expected: the ledge grab or the rope catch works after the wall run, with no stuck state.
- Observed: ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

### 12. General: spasms, pops, stuck states and console errors
- Scene: any scene from items 1 to 11.
- Steps: play through items 1 to 11. Watch the legs and body. Check the console after each scene.
- Expected: no leg spasm or twitch, no pop, no stuck state. The console has no red errors.
- Observed (list the item number for each problem and the console errors): ______
- Severity (S1 / S2 / S3 / S4): ______
- [ ] Pass [ ] Fail

## Fog tuning notes (JAM-042, 2026-12-06)
Tune in Assets/_Game/VFX/VolumetricFog/VolumetricFog_Jungle.asset:
- Density: overall thickness. Keep it at 0.004 or above while the far clip is 800 m.
- Base Height / Height Falloff: where the fog layer sits. Higher falloff gives clearer sky gaps.
- Albedo / Ambient Color: tint.
- Anisotropy / Main Light Intensity: strength of the light shafts.
- Max Opacity: limit on distant haze.
- Steps / Resolution: quality tier. 48 steps at half res costs +0.95 ms; 12 steps at quarter res costs +0.21 ms.
Check: no banding, no flicker while walking, no glowing outline on leaves against the sky, mountains don't look cut out, water doesn't look over-fogged.

## Build check 2026-12-06 (Lewis): jungle + audio + fog + knife + dust + 1.3x + LOD/chunks
None of this has been play-tested by an agent. Open Assets/_Game/Scenes/Jungle_Map_Main.unity and press Play.
1. Spawn: the Scout is on the trail, the camera is behind her, she is 1.3x bigger. She should not drift with no input pressed.
2. Moves at 1.3x: jump, ledge grab and pull-up, shimmy, vault, wall run, edge catch, roll. Hands should reach ledges and the body should not clip walls. Rope moves are in CharacterTest.
3. Knife: the real Jungle Knife sits in her right fist in idle, run, climb and combos 1-3, blade forward, no body clipping.
4. Audio: footsteps (dirt or stone), jump and land grunts, ledge crumble, knife swings with grunts, rope creak, rope release whoosh (no "whoo" voice since JAM-063), wall run. Jungle ambience plays. Voice dips the other sounds. After a fall over 10 m, the annoyed line plays when you move again.
5. Dust: puffs on paths and dirt, green flecks on grass, grit on rock, a ring on landing, crumble when grabbing a ledge. Should look subtle, with no hard edge where dust meets the ground.
6. Fog: haze with depth and light shafts, no flicker or banding while walking, plain sky (clouds are clipped at the 800 m far clip).
7. Chunks: the console shows [ChunkStreamer] loaded lines. No rocks missing along the trail or at cell edges, no hitch above about 16 ms. Rocks and cliffs pop between LODs a bit at most (if it's too much, set lodBias to 1.6).
8. Shadows: 3 cascades, Medium soft. Check for seams.

## Temple interiors (JAM-071) - Lewis
| # | Step | Expected |
|---|---|---|
| 1 | Climb SM_JungleTemple (small) stairs onto the summit shrine | Instant move into the Small interior on the landing, facing the hall; no camera sweep; no console errors |
| 2 | Walk back into the glowing entry doorway | Back on the small temple's stairs, facing down them |
| 3 | Small: dart hall vault, parkour gap blocks, fall in the pit | Jumps are makeable; a fall respawns at the checkpoint before the gap |
| 4 | Small: reach the shrine gate behind the altar | Teleport out to the small temple's stairs |
| 5 | Any of the 4 JungleTemple2 copies -> Medium; exit | Exit returns to the same copy entered |
| 6 | Medium wall-run over the spike pit | Run wall catches; spikes hurt (20) and respawn at the corridor checkpoint |
| 7 | Large: causeway, dais stairs, ledge shimmy (jump to the left-wall ledge from the terrace) | Ledge grabs and shimmies to the far terrace |
| 8 | Medium rope hall (run from the corridor, jump at the rope), Large gallery (two ropes, platform between) | Air-grab catches the rope; a full swing lands on the far side; a miss falls and respawns at the hall checkpoint |
| 10 | Look at each glowing doorway from the side and close up | Glow fills the opening; no sky, void or outside visible; touching it teleports |
| 9 | Look around every room | No z-fighting, holes, pink materials or dark unlit rooms; textures read as stone |

