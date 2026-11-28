namespace Bvn.Core
{
    /// <summary>Mirror of FighterAction.as flags governing state transitions and frame cancels.</summary>
    public sealed class FighterActionFlags
    {
        public bool IsMoving;
        public bool IsJumping;
        public bool IsDefensing;
        public bool IsDefenseHiting;
        public bool IsDashing;
        public bool IsHurting;
        public bool IsHurtFlying;
        public bool IsHurtDown;
        public bool IsAttacking;
        public bool IsBisha;
        public bool IsBishaSuper;

        public string Attack;
        public string Skill1;
        public string Skill2;
        public string Zhao1;
        public string Zhao2;
        public string Zhao3;
        public string Dash;
        public string Jump;
        public string JumpQuick;
        public string Bisha;
        public string BishaUp;
        public string BishaSuper;
        public string AttackAir;
        public string SkillAir;
        public string BishaAir;
        public string Catch1;
        public string Catch2;
        public string WaiKai;
        public string WaiKaiW;
        public string WaiKaiS;

        public string TouchFloor;
        public bool TouchFloorBreakAct;

        public string HitTarget;
        public string HitTargetChecker;
        public string HurtAction;

        public bool AirMove = true;
        public int AirHitTimes = BvnConfig.AirHitTimesMax;
        public int JumpTimes = BvnConfig.JumpTimesMax;

        public bool HurtBig;
        public bool DefenseOk;
        public bool IsDefenseBreak;

        public int CdBisha;
        public int CdBishaSuper;

        public void ClearAction()
        {
            Attack = null;
            Skill1 = null;
            Skill2 = null;
            Zhao1 = null;
            Zhao2 = null;
            Zhao3 = null;
            Dash = null;
            Jump = null;
            JumpQuick = null;
            Bisha = null;
            BishaUp = null;
            BishaSuper = null;
            AttackAir = null;
            SkillAir = null;
            BishaAir = null;
            Catch1 = null;
            Catch2 = null;
            WaiKai = null;
            WaiKaiW = null;
            WaiKaiS = null;
            TouchFloor = null;
            TouchFloorBreakAct = false;
            HitTarget = null;
            HitTargetChecker = null;
            IsAttacking = false;
            IsBisha = false;
            IsBishaSuper = false;
        }

        public void ClearState()
        {
            ClearAction();
            IsMoving = false;
            IsJumping = false;
            IsDefensing = false;
            IsDefenseHiting = false;
            IsDashing = false;
            IsHurting = false;
            IsHurtFlying = false;
            IsHurtDown = false;
            HurtAction = null;
            DefenseOk = false;
            IsDefenseBreak = false;
        }

        public void RenderCooldowns()
        {
            if (CdBisha > 0) CdBisha--;
            if (CdBishaSuper > 0) CdBishaSuper--;
        }
    }
}
