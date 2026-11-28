namespace Bvn.Core
{
    /// <summary>
    /// Exact frame-rate, physics, gravity, energy, qi, hurt, and defense constants
    /// ported directly from GameConfig.as.
    /// </summary>
    public static class BvnConfig
    {
        public const float GameWidth = 800f;
        public const float GameHeight = 600f;
        public const int FpsGame = 60;
        public const int FpsAnimate = 30;
        public const int FpsUi = 30;

        public const float Gravity = 12f;
        public const float GravityAdd = 1.2f;
        public const float GravityOnFloor = 4f;

        public const float SpeedPlusDefault = 0.5f;
        public const float SpeedPlusMoveDamping = 2f;
        public const float JumpDamping = 0.5f;

        public const float HurtJumpResumeTime = 0.8f;
        public const float HurtHoldTimeMin = 0.1f;
        public const float HurtHoldTimeMax = 1.5f;
        public const float HurtYAddInAir = 3f;
        public const float HurtYAdd = 6f;
        public const float HurtDampingX = 0.5f;
        public const float HurtDampingY = 0.5f;
        public const int HurtGapFrame = 15;
        public const int HurtFlyDampingX = 0; // applied with BaseGameSprite setDamping(0, 0) / GameConfig
        public const float HurtFlyDampingY = 0.1f;

        public const float HitFloorDampingX = 2f;
        public const float HitFloorDampingXHeavy = 4f;
        public const float HitFloorTanYMin = 3f;
        public const float HitFloorTanYMax = 8f;
        public const int HitDownFrame = 30;
        public const int HitDownFrameHeavy = 42;

        public const int SteelHurtGapFrame = 4;
        public const float SteelHurtHpPercent = 0.65f;

        public const int JustDefenseFrames = 6;
        public const int DefenseHoldFrameMin = 5;
        public const int DefenseHoldFrameMax = 15;
        public const int DefenseHoldFrameDown = 10;
        public const int DefenseGapFrameDown = 12;
        public const float DefenseDampingX = 1f;
        public const float DefenseLoosenRate = 0.25f;
        public const int BreakDefGapFrame = 30;
        public const int BreakDefDownGapFrame = 18;
        public const int BreakDefHoldFrame = 42;

        public const int QiMax = 300;
        public const float QiAddHitRate = 1.6f;
        public const float QiAddBeHitRate = 1.2f;
        public const float QiAddDefenseRate = 0.8f;
        public const int QiAddHitMax = 15;
        public const int QiAddBeHitMax = 12;
        public const int QiAddDefenseMax = 8;

        public const float GhostStepQiCost = 60f;
        public const float GhostStepEnergyCost = 80f;
        public const int GhostStepAnimateFrames = 12;
        public const int ExplodePauseFrames = 42;
        public const int ExplodeHitFrames = 10;
        public const int ExplodeSteelFrames = 60;
        public const int ReplaceSkillPauseFrames = 60;
        public const int ReplaceSkillInvulnFrames = 30;

        public const float EnergyMax = 100f;
        public const float EnergyAddNormal = 2f;
        public const float EnergyAddAttacking = 0.8f;
        public const float EnergyAddDefense = 1f;
        public const float EnergyAddOverload = 1.6f;
        public const float EnergyAddOverloadPer = 0.4f;

        public const float FzQiMax = 100f;
        public const float FzQiAddRate = 0.15f;

        public const float DefaultHpMax = 1000f;
        public const int DefaultRoundTimeSec = 60;
        public const int AirHitTimesMax = 1;
        public const int JumpTimesMax = 2;
        public const int HurtDownJumpCost = 30;

        public static float ClampF(float v, float min, float max) => v < min ? min : (v > max ? max : v);
        public static int ClampI(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    }
}
