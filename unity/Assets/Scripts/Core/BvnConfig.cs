namespace Bvn.Core
{
    /// <summary>
    /// Simulation settings. Hurt and guard durations use animation frames at 30 Hz.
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
        public const float HurtDampingX = 0.1f;
        public const float HurtDampingY = 0.5f;
        public const int HurtFrameOffset = 3;
        public const int HurtGapFrame = 4;
        public const int HurtFlyDampingX = 0; // applied with BaseGameSprite setDamping(0, 0) / GameConfig
        public const float HurtFlyDampingY = 0.5f;

        public const float HitFloorDampingX = 2f;
        public const float HitFloorDampingXHeavy = 4f;
        public const float HitFloorTanYMin = 3f;
        public const float HitFloorTanYMax = 8f;
        public const int HitDownFrame = 15;
        public const int HitDownFrameHeavy = 30;

        public const int SteelHurtDownGapFrame = 10;
        public const int SteelHurtGapFrame = 4;
        public const float SteelHurtHpPercent = 0.65f;

        public const int JustDefenseFrames = 6;
        public const int DefenseHoldFrameMin = 5;
        public const int DefenseHoldFrameMax = 10;
        public const int DefenseHoldFrameDown = 10;
        public const int DefenseGapFrameDown = 8;
        public const float DefenseDampingX = 1f;
        public const int DefenseGapFrame = 4;
        public const float DefenseLoseHpRate = 0.05f;
        public const float DefenseBreakEnergyRate = 0.9f;
        public const int BreakDefGapFrame = 4;
        public const int BreakDefDownGapFrame = 10;
        public const int BreakDefHoldFrame = 42;

        public const int QiMax = 300;
        public const float QiAddHitRate = 0.17f;
        public const float QiAddBeHitRate = 0.08f;
        public const float QiAddHitBulletRate = 0.1f;
        public const float QiAddHitAttackerRate = 0.13f;
        public const float QiAddHitAssisterRate = 0.15f;
        public const int QiAddHitMax = 15;
        public const int QiAddBeHitMax = 20;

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
        public const float EnergyAddAttacking = 1.1f;
        public const float EnergyAddDefense = 0.8f;
        public const float EnergyAddOverload = 0.6f;
        public const float EnergyOverloadResume = 30f;
        public const float EnergyUseCooldown = 0.8f;

        public const float FzQiMax = 100f;
        public const float FzQiAddRate = 0.2f;

        public const float DefaultHpMax = 1000f;
        public const int DefaultRoundTimeSec = 60;
        public const int AirHitTimesMax = 1;
        public const int JumpTimesMax = 2;
        public const int HurtDownJumpCost = 30;

        public static float ClampF(float v, float min, float max) => v < min ? min : (v > max ? max : v);
        public static int ClampI(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    }
}
