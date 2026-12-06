using UnityEngine;

namespace GameJam
{
    /// <summary>The set of cues PlayerAudio plays. One asset (Audio/Config/PlayerAudioCues.asset); a missing entry is silent with one warning.</summary>
    [CreateAssetMenu(menuName = "GameJam/Audio/Player Audio Cues", fileName = "PlayerAudioCues")]
    public sealed class PlayerAudioCues : ScriptableObject
    {
        [Header("Voice")]
        public SoundCue jumpVO, hardLandVO, ledgeGrabVO, climbUpVO, edgeCatchVO, ropeReleaseVO, wallJumpVO;
        public SoundCue atk1VO, atk2VO, atk3VO, barkVO, hurtLightVO, hurtHeavyVO, deathVO, respawnVO, fallVO;

        [Header("Movement")]
        public SoundCue landLight, landHeavy, roll, vault, wallRunLoop, wallJump;
        public SoundCue crumble, scrape, climbPullup;
        public SoundCue stepDirt, stepStone;

        [Header("Rope")]
        public SoundCue ropeGrab, ropeCreakLoop, ropeSwingPass, ropeRelease;

        [Header("Knife")]
        public SoundCue swingLight, swingHeavy, impactFlesh, impactStone;

        [Header("Player")]
        public SoundCue deathSfx, respawnSfx;
    }
}
