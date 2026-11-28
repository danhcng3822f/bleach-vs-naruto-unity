namespace Bvn.Core
{
    public enum FighterActionState
    {
        Normal = 0,
        AttackIng = 10,
        SkillIng = 11,
        BishaIng = 12,
        BishaSuperIng = 13,
        JumpIng = 14,
        DashIng = 15,
        HurtActIng = 16,
        DefenseIng = 20,
        HurtIng = 21,
        HurtFlying = 22,
        HurtDown = 23,
        HurtDownTan = 24,
        Dead = 30,
        Freeze = 40,
        WanKaiIng = 50,
        KaiChang = 60,
        Win = 61,
        Lose = 62
    }

    public enum FighterDefenseType
    {
        Sword = 0,
        Hand = 1
    }

    public enum FighterHurtType
    {
        Hurt = 0,
        HurtFly = 1
    }

    public enum FighterHurtFlyType
    {
        NoHurtFly = 0,
        HurtFlyIng = 1,
        HurtFlyFall = 2,
        HurtFlyTan = 3,
        HurtFlyLie = 4
    }

    public enum FighterHitFloorType
    {
        Tan = 0,
        Normal = 1,
        Heavy = 2
    }

    public enum HitType
    {
        None = 0,
        Kan = 1,
        Da = 2,
        DaHeavy = 3,
        Magic = 4,
        MagicHeavy = 5,
        KanHeavy = 6,
        Fire = 7,
        Ice = 8,
        Electric = 9,
        Stone = 10,
        Catch = 11
    }

    public enum GameMode
    {
        TeamArcade = 10,
        TeamVsPeople = 11,
        TeamVsCpu = 12,
        TeamWatch = 13,
        SingleArcade = 20,
        SingleVsPeople = 21,
        SingleVsCpu = 22,
        SingleWatch = 23,
        Survivor = 30,
        Training = 40,
        MusouArcade = 100
    }

    public enum TrainingDummyMode
    {
        Stand = 0,
        AlwaysGuard = 1,
        RandomGuard = 2,
        CpuCombat = 3
    }

    /// <summary>Exact frame label constants from FighterSpecialFrame.as.</summary>
    public static class FighterSpecialFrame
    {
        public const string Idle = "站立";
        public const string Walk = "走";
        public const string Dash = "瞬步";
        public const string JumpStart = "起跳";
        public const string Jump = "跳";
        public const string JumpIng = "跳中";
        public const string Fall = "落";
        public const string TouchFloor = "落地";
        public const string JumpAttack = "跳砍";
        public const string JumpSkill = "跳招";
        public const string JumpSkillUp = "跳招-上";
        public const string JumpSkillDown = "跳招-下";
        public const string Attack1 = "砍1";
        public const string Skill1 = "砍技1";
        public const string Skill2 = "砍技2";
        public const string Zhao1 = "招1";
        public const string Zhao2 = "招2";
        public const string Zhao3 = "招3";
        public const string Bisha = "必杀";
        public const string BishaUp = "上必杀";
        public const string BishaSuper = "超必杀";
        public const string BishaAir = "空中必杀";
        public const string Catch1 = "摔1";
        public const string Catch2 = "摔2";
        public const string Defense = "防御";
        public const string DefenseResume = "防御恢复";
        public const string Hurt = "被打";
        public const string HurtFly = "击飞";
        public const string HurtFlyFall = "击飞_落";
        public const string HurtFlyTan = "击飞_弹";
        public const string HurtFlyLie = "击飞_倒";
        public const string HurtFlyUp = "击飞_起";
        public const string HurtDownJump = "起身";
        public const string Bankai = "万解";
        public const string BankaiW = "万解W";
        public const string BankaiS = "万解S";
        public const string SayIntro = "开场";
        public const string Win = "胜利";
        public const string Lose = "失败";
    }

    public static class GameModeUtil
    {
        public static bool IsTeamMode(GameMode mode) =>
            mode == GameMode.TeamArcade || mode == GameMode.TeamVsPeople ||
            mode == GameMode.TeamVsCpu || mode == GameMode.TeamWatch;

        public static bool IsVsPeople(GameMode mode) =>
            mode == GameMode.TeamVsPeople || mode == GameMode.SingleVsPeople;

        public static bool IsVsCpu(GameMode mode) =>
            mode == GameMode.TeamVsCpu || mode == GameMode.SingleVsCpu ||
            mode == GameMode.TeamArcade || mode == GameMode.SingleArcade ||
            mode == GameMode.Survivor || mode == GameMode.MusouArcade;

        public static bool IsArcade(GameMode mode) =>
            mode == GameMode.TeamArcade || mode == GameMode.SingleArcade;

        public static bool IsWatch(GameMode mode) =>
            mode == GameMode.TeamWatch || mode == GameMode.SingleWatch;

        public static bool IsHeavyHit(HitType ht) =>
            ht == HitType.KanHeavy || ht == HitType.DaHeavy || ht == HitType.MagicHeavy ||
            ht == HitType.Fire || ht == HitType.Ice || ht == HitType.Electric;
    }
}
