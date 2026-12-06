# Audio (JAM-040)

Player voice and sound effects are driven by `PlayerAudio` (on Player.prefab) from existing player events. Cues are data (`SoundCue` assets under `Assets/_Game/Audio/Config/`, collected in `PlayerAudioCues.asset`). Mixer: `Assets/_Game/Audio/GameMixer.mixer`.

## Mixer
Master > Music, SFX (> Ambience, Footsteps), Voice. Exposed (dB) parameters: MasterVolume, MusicVolume, SFXVolume, VoiceVolume, AmbienceVolume, FootstepsVolume.
Settings menu: `GameAudio.SetUserVolume01(mixer, GameAudio.Sfx, 0.7f)` (0..1, saved in PlayerPrefs `audio.vol.<param>`; `GameAudio.ApplyAll(mixer)` on start, which PlayerAudio does).
Ducking: while a voice line plays, PlayerAudio lowers MusicVolume by 6 dB and SFXVolume by 3 dB (attack 0.06 s, release 0.5 s). The duck is added on top of the user's slider value inside `GameAudio`, so sliders and duck never fight. No Duck Volume effect or snapshot is used.

## Event to cue
| Event | SFX | Voice |
|---|---|---|
| Jumped | none | VO_JUMP_01/02 |
| Landed, impact < 11.5 m/s | LAND_LIGHT | none |
| Landed, 11.5 to 14 | LAND_HEAVY | VO_HARDLAND |
| Landed, >= 14 (roll tier) | ROLL | VO_HARDLAND |
| RollStarted | ROLL | none |
| GrabbedLedge | ROCK_CRUMBLE_01/02 | VO_LEDGEGRAB |
| Shimmy (hanging, input) | ROCK_SCRAPE (0.9 s cooldown) | none |
| ClimbStarted | CLIMB_PULLUP | VO_CLIMBUP |
| EdgeCatchStarted | VAULT_02 + CRUMBLE (delayed to the palm landing) | VO_EDGECATCH |
| VaultStarted | VAULT_02 | none |
| RopeGrabbed / RopeCaught | ROPE_GRAB; creak loop starts | none |
| Swinging | ROPE_CREAK loop, volume and pitch by SwingSpeed; ROPE_SWING_02 at the bottom of the arc when SwingSpeed >= 0.35 | none |
| RopeReleased | ROPE_RELEASE; creak stops | VO_ROPEREL |
| WallRunStarted / Ended | WALLRUN loop on / off | none |
| WallJumped | WALLJUMP | VO_WALLJUMP |
| Swing step 1 / 2 / 3 | SWING_01 / SWING_01 (pitch up) / SWING_03 | VO_ATK1 / VO_ATK2 / none (VO_ATK3_01 rejected by Lewis 2026-12-06) |
| Hit window, knife tip ray hits static geometry (once per swing) | KNIFE_STONE_01 | none |
| Foot plant (JAM-046: `FootPlantDetector` watches the humanoid foot bones; fires when a lifted foot comes back to its floor height; grounded Normal mode, speed >= 0.6 m/s, not rolling/vaulting/wall running, quiet 0.14 s after a landing) | STEP_DIRT_01/02 on Dirt, Path, Grass; STEP_STONE_01 otherwise. Clips trimmed to 0.16 to 0.22 s, level 0.42 x speed factor, pitch 0.92 to 1.08 (never within 0.04 of the last step), cue volume 0.8 to 1 | none |
| Long fall (> 10 m total drop at a landing, ledge grab or rope grab) | none | VO_FALL_01/02 once the player moves or climbs again (0.9 s later, expires after 25 s, 30 s cooldown) |

Annoyed lines (VO_FALL: long fall and WaterHazard splash) are OFF by default everywhere. They play only while the player is inside an `AnnoyedVoiceZone` (World/, trigger collider, point-tested; Lewis decides where to place zones, none placed yet), or when a WaterHazard has `forceAnnoyedLine` on. `PlayerAudio.PlayAnnoyed(bool force = false)` applies the gate.

Cooldowns are per cue (0.12 to 1 s; VO_FALL 30 s, bark 4 s). One voice line plays at a time; a new line interrupts only if its `voicePriority` is equal or higher. Teleport, disable and respawn stop every loop and clip. A missing cue or clip is silent with one warning.

## For the future health system (public methods on PlayerAudio)
- `PlayDeath()`: death thud, VO_DEATH, stops loops.
- `PlayHurt(float severity)`: below 0.5 VO_HURT_01, otherwise VO_HURT_02.
- `PlayRespawn()`: respawn shimmer and VO_RESPAWN "Rise... I need help."
- `PlayBark()`: VO_BARK_01 or 02, 4 s cooldown.
- `PlayImpact(bool flesh)`: KNIFE_FLESH_03 or KNIFE_STONE_01, for the damage system.

## Events for VFX
`PlayerAudio.Footstep(Vector3 pos, SurfaceType surface, float speed01)` and `PlayerAudio.Landed(Vector3 pos, SurfaceType surface, float impact01)`. Surface comes from `SurfaceResolver.Resolve(RaycastHit)`: terrain by dominant layer name, other colliders from an optional `SurfaceTag` or rock/wood names, else Default.

## Debug
`PlayerAudio.TotalPlays`, `LastCue`, `CountOf("Cue_VO_Jump")`, `FootstepEvents`, `ActiveSources`.

## Setup menus (Editor)
GameJam > Audio > Run All Setup (or Apply Import Settings, Build Mixer, Build Cues, Add PlayerAudio To Player Prefab, Build Ambience Prefab). All re-runnable.

## Known gaps
- Captions: not implemented. Voice.csv holds the subtitle text; a caption component should subscribe to a future `PlayerAudio.VoicePlayed` event.
- No music yet (Music group is empty).
- All player cues are 2D. 3D cues are supported by `SoundCue` for enemies later.
- Footstep sets are thin: one stone clip (pitch-varied), two dirt clips.
