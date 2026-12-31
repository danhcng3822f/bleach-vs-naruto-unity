namespace Bvn.Core
{
    /// <summary>
    /// Serializable per-tick player input snapshot matching FighterKeyCtrl.as (Normal & Classic modes).
    /// Designed so future lockstep netplay can exchange InputSnapshot frames verbatim.
    /// </summary>
    public struct InputSnapshot
    {
        public bool Up;
        public bool Down;
        public bool Left;
        public bool Right;
        public bool Attack;
        public bool Jump;
        public bool Dash;
        public bool Skill;
        public bool SuperSkill;
        public bool Special;
        public bool Wankai;

        public bool PrevAttack;
        public bool PrevJump;
        public bool PrevDash;
        public bool PrevSkill;
        public bool PrevSuperSkill;
        public bool PrevSpecial;
        public bool PrevWankai;

        public int AttackJustDownFrames;
        public int JumpJustDownFrames;
        public int DashJustDownFrames;
        public int SkillJustDownFrames;
        public int SuperJustDownFrames;

        // Keep short taps until the next fixed step on high-refresh displays.
        public InputSnapshot WithPendingButtons(InputSnapshot latest)
        {
            latest.Attack |= Attack;
            latest.Jump |= Jump;
            latest.Dash |= Dash;
            latest.Skill |= Skill;
            latest.SuperSkill |= SuperSkill;
            latest.Special |= Special;
            latest.Wankai |= Wankai;
            return latest;
        }

        public void BeginTick(in InputSnapshot prev)
        {
            PrevAttack = prev.Attack;
            PrevJump = prev.Jump;
            PrevDash = prev.Dash;
            PrevSkill = prev.Skill;
            PrevSuperSkill = prev.SuperSkill;
            PrevSpecial = prev.Special;
            PrevWankai = prev.Wankai;

            // Mirror GameInputer.listenKeys(..., 2) 2-frame justDown buffer
            AttackJustDownFrames = (Attack && !prev.Attack) ? 2 : (prev.AttackJustDownFrames > 0 ? prev.AttackJustDownFrames - 1 : 0);
            JumpJustDownFrames = (Jump && !prev.Jump) ? 2 : (prev.JumpJustDownFrames > 0 ? prev.JumpJustDownFrames - 1 : 0);
            DashJustDownFrames = (Dash && !prev.Dash) ? 2 : (prev.DashJustDownFrames > 0 ? prev.DashJustDownFrames - 1 : 0);
            SkillJustDownFrames = (Skill && !prev.Skill) ? 2 : (prev.SkillJustDownFrames > 0 ? prev.SkillJustDownFrames - 1 : 0);
            SuperJustDownFrames = (SuperSkill && !prev.SuperSkill) ? 2 : (prev.SuperJustDownFrames > 0 ? prev.SuperJustDownFrames - 1 : 0);
        }

        private bool IsAttackTrig(bool classicMode) => classicMode ? Attack : AttackJustDownFrames > 0;
        private bool IsJumpTrig(bool classicMode) => classicMode ? Jump : JumpJustDownFrames > 0;
        private bool IsDashTrig(bool classicMode) => classicMode ? Dash : DashJustDownFrames > 0;
        private bool IsSkillTrig(bool classicMode) => classicMode ? Skill : SkillJustDownFrames > 0;
        private bool IsSuperTrig(bool classicMode) => classicMode ? SuperSkill : SuperJustDownFrames > 0;

        public bool MoveLeft() => Left && !Right;
        public bool MoveRight() => Right && !Left;
        public bool Defense() => Down;
        public bool AttackNormal(bool classic) => IsAttackTrig(classic) && !(Up || Down || Jump);
        public bool JumpAction(bool classic) => IsJumpTrig(classic) && !Attack;
        public bool JumpQuick(bool classic) => !classic && IsJumpTrig(false) && !Attack;
        public bool JumpDown(bool classic) => Down && IsJumpTrig(classic);
        public bool DashAction(bool classic) => IsDashTrig(classic) && !(Up || Down);
        public bool DashJump(bool classic) => IsDashTrig(classic);
        public bool Skill1(bool classic) => Down && IsAttackTrig(classic);
        public bool Skill2(bool classic) => Up && IsAttackTrig(classic);
        public bool Zhao1(bool classic) => IsSkillTrig(classic) && !Up && !Down;
        public bool Zhao2(bool classic) => Down && IsSkillTrig(classic);
        public bool Zhao3(bool classic) => Up && IsSkillTrig(classic);
        public bool Catch1() => AttackJustDownFrames > 0 && (Left || Right);
        public bool Catch2() => SkillJustDownFrames > 0 && (Left || Right);
        public bool Bisha(bool classic) => IsSuperTrig(classic) && !(Up || Down);
        public bool BishaUp(bool classic) => IsSuperTrig(classic) && Up;
        public bool BishaSuper(bool classic) => IsSuperTrig(classic) && Down;
        public bool Assist() => Special;
        public bool AttackAir(bool classic) => IsAttackTrig(classic);
        public bool SkillAir(bool classic) => IsSkillTrig(classic);
        public bool BishaAir(bool classic) => IsSuperTrig(classic);
        public bool WankaiNormal() => Wankai && !(Up || Down);
        public bool WankaiW() => Up && Wankai;
        public bool WankaiS() => Down && Wankai;
        public bool GhostStep(bool classic) => IsDashTrig(classic) && Down;
        public bool GhostJump(bool classic) => IsDashTrig(classic) && Up;
        public bool GhostJumpDown(bool classic) => IsDashTrig(classic) && Down;
    }
}
