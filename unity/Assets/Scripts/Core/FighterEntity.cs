using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    /// <summary>
    /// Core fighter entity reproducing BaseGameSprite.as + FighterMain.as + FighterMcCtrler.as +
    /// FighterMcActionCtrl.as + FighterMcHurtCtrl.as physics, states, cancels, buffs, and hurt flow.
    /// </summary>
    public sealed class FighterEntity : ITimelineHost
    {
        public int EntityId;
        public int TeamId;
        public string PackId;
        public string VariantId;
        public string DisplayName;
        public FighterBundleData Bundle;
        public FighterVariantData Variant;
        public SpriteTimelineData ActiveMc;
        public HitModel HitModel;

        public bool IsActive = true;
        public bool IsAlive = true;
        public bool IsCpu;
        public bool ClassicMode;

        // World transform in Flash Y-down pixels
        public float X;
        public float Y;
        public int Direct = 1;

        // Physics velocities & dampings (BaseGameSprite.as)
        public float VecX;
        public float VecY;
        public float DampX;
        public float DampY;
        public float Vec2X;
        public float Vec2Y;
        public float Damp2X;
        public float Damp2Y;
        public bool IsApplyG = true;
        public bool IsInAir;
        public float GravityAcc;
        public bool IsCross;
        public bool IsAllowBeHit = true;
        internal bool CanReceiveHit => IsAlive && IsAllowBeHit && _beHitGap == 0;
        public bool Visible = true;

        // Combat Stats
        public float Hp = BvnConfig.DefaultHpMax;
        public float HpMax = BvnConfig.DefaultHpMax;
        public float HpRedTrail = BvnConfig.DefaultHpMax;
        public float Qi;
        public float Energy = BvnConfig.EnergyMax;
        public float EnergyMax = BvnConfig.EnergyMax;
        public bool EnergyOverLoad;
        public float FzQi = BvnConfig.FzQiMax;
        public float Speed = 6f;
        public float JumpPower = 15f;
        public float Heavy = 2f;
        public FighterDefenseType DefenseType = FighterDefenseType.Hand;

        // Buff multipliers
        public float AttackRate = 1f;
        public float DefenseRate = 1f;
        public float SpeedBuffMult = 1f;
        private int _atkBuffFrames;
        private int _defBuffFrames;
        private int _spdBuffFrames;

        // State machine
        public FighterActionState ActionState = FighterActionState.Normal;
        public FighterActionFlags Action = new FighterActionFlags();
        public FighterHurtFlyType HurtFlyState = FighterHurtFlyType.NoHurtFly;
        public int ComboCount;
        public int CurrentHurtDamage;
        public string LastHitId;

        // Animation timeline state
        public int CurrentFrame = 1; // 1-based on ActiveMc
        public bool Playing = true;
        public string DoingAction;
        public string DoingAirAction;
        private string _loopLabel;
        private int _frameRevision;

        // Hurt / Defense / SteelBody timers
        private int _hurtHoldFrame;
        private int _beHitGap;
        private int _defenseHoldFrame;
        private int _justDefenseFrame;
        private bool _isSteelBody;
        private bool _steelSuper;
        private int _steelTimer;
        private bool _ghostStepIng;
        private int _ghostStepTimer;
        private int _ghostStepType;
        private float _ghostJumpRestoreVecY;
        private int _explodeHitFrames;
        private HitVo _explodeHitVo;
        private int _replaceSkillInvulnFrames;
        private float _hurtYMin;
        private int _hurtFloorTouchCount;
        private bool _isHeavyDownAttack;
        private bool _isBishaHit;
        private bool _hurtBreakHit;
        private string _activeSpecialStatus;
        private int _dropFloorIgnoreFrames;
        private int _hurtDownTimer;
        private int _energyCooldown;

        public bool IsGhostStepping => _ghostStepIng;
        public int GhostStepType => _ghostStepType;
        public bool IsExplodeActive => _explodeHitFrames > 0;
        public bool IsHurtBreakHit => _hurtBreakHit;
        public bool IsGlowActive { get; private set; }
        public int GlowColorRgb { get; private set; } = 0xFFFFFF;
        public int ActiveFormFrame => _overrideFormFrame > 0 ? _overrideFormFrame : ((Variant?.StartFrame ?? 1) + 1);
        private int _overrideFormFrame;

        // Hit tracking for justHit / targetInRange
        private readonly HashSet<string> _justHitIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _hitEnemyOnce = new HashSet<string>(StringComparer.Ordinal);
        private string _moveTargetFollowMc;
        private float _moveTargetSpeedX;
        private float _moveTargetSpeedY;
        private float _moveTargetOffX;
        private float _moveTargetOffY;
        private bool _hasMoveTarget;

        // Input state
        public InputSnapshot Input;
        private InputSnapshot _prevInput;
        public FighterAiController Ai;
        public CatalogVariantEntry AssistCatalog;

        private readonly TimelineAstVm _vm = new TimelineAstVm();
        private readonly MatchEngine _engine;

        // Expose timeline sub-hosts ($mc_ctrler, $fighter_ctrler, $effect_ctrler, parent)
        private readonly string _mcProxyTag = "$mc_ctrler";

        public FighterEntity(MatchEngine engine, int entityId, int teamId, FighterBundleData bundle, string variantId, float hpMax)
        {
            _engine = engine;
            EntityId = entityId;
            TeamId = teamId;
            Bundle = bundle;
            PackId = bundle.Pack;
            Variant = bundle.GetVariant(variantId);
            VariantId = Variant?.Id ?? variantId;
            HpMax = hpMax;
            Hp = hpMax;
            HpRedTrail = hpMax;

            ApplyVariant(Variant);
        }

        public void ApplyVariant(FighterVariantData v)
        {
            ApplyForm(v, isInitialVariant: true);
        }

        private void ApplyForm(FighterVariantData v, bool isInitialVariant)
        {
            if (v == null) return;
            if (isInitialVariant)
            {
                Variant = v;
                VariantId = v.Id;
                _overrideFormFrame = 0;
            }
            else
            {
                _overrideFormFrame = v.StartFrame + 1;
                if (v.BishaFaces.Count > 0)
                {
                    foreach (var kv in v.BishaFaces)
                        if (Variant != null && !Variant.BishaFaces.ContainsKey(kv.Key))
                            Variant.BishaFaces[kv.Key] = kv.Value;
                }
            }
            if (v.Speed > 0f) Speed = v.Speed;
            if (v.JumpPower > 0f) JumpPower = v.JumpPower;
            if (v.Heavy > 0f) Heavy = v.Heavy;
            DefenseType = v.DefenseType;
            if (v.Hits.Count > 0) HitModel = new HitModel(v.Hits);
            if (Bundle.Mcs.TryGetValue(v.McId, out var tl))
                ActiveMc = tl;
            if (v.ExtraStmts != null && v.ExtraStmts.Count > 0)
                _vm.Execute(v.ExtraStmts, this);
        }

        public TimelineFrameData GetCurrentFrameData()
        {
            if (ActiveMc == null || ActiveMc.Frames.Count == 0) return null;
            int idx = BvnConfig.ClampI(CurrentFrame - 1, 0, ActiveMc.Frames.Count - 1);
            return ActiveMc.Frames[idx];
        }

        public FloatRect GetBodyRect()
        {
            var fd = GetCurrentFrameData();
            if (fd != null && fd.Bdmn.HasValue && !fd.Bdmn.Value.IsEmpty)
                return fd.Bdmn.Value.Transform(X, Y, Direct);
            // Default fallback body around feet if a frame lacks bdmn
            return new FloatRect(X - 18f, Y - 70f, 36f, 70f);
        }

        public bool WasKilledByBisha;

        public void ResetForRound(float spawnX, float spawnY, int direct, bool fullReset)
        {
            X = spawnX;
            Y = Math.Min(spawnY, _engine.Map.PlayerBottom);
            Direct = direct;
            VecX = VecY = DampX = DampY = Vec2X = Vec2Y = Damp2X = Damp2Y = 0f;
            GravityAcc = 0f;
            IsInAir = Y < _engine.Map.PlayerBottom - 2f;
            IsCross = false;
            IsAllowBeHit = true;
            Visible = true;
            IsApplyG = true;
            _isSteelBody = false;
            _steelTimer = 0;
            _ghostStepIng = false;
            _ghostStepTimer = 0;
            _ghostStepType = 0;
            _ghostJumpRestoreVecY = 0f;
            _explodeHitFrames = 0;
            _explodeHitVo = null;
            _replaceSkillInvulnFrames = 0;
            _hurtYMin = Y;
            _dropFloorIgnoreFrames = _hurtHoldFrame = _hurtDownTimer = _beHitGap = 0;
            _defenseHoldFrame = _justDefenseFrame = _energyCooldown = 0;
            _prevInput = Input = default;
            Action.JumpTimes = BvnConfig.JumpTimesMax;
            Action.AirHitTimes = BvnConfig.AirHitTimesMax;
            Action.AirMove = true;
            _hurtFloorTouchCount = 0;
            _isHeavyDownAttack = false;
            _isBishaHit = false;
            _hurtBreakHit = false;
            ClearSpecialStatus();
            _hasMoveTarget = false;
            Action.ClearState();
            HurtFlyState = FighterHurtFlyType.NoHurtFly;
            ActionState = FighterActionState.Normal;
            if (fullReset)
            {
                Hp = HpMax;
                HpRedTrail = HpMax;
                Energy = EnergyMax;
                EnergyOverLoad = false;
                FzQi = BvnConfig.FzQiMax;
                Qi = _engine.Setup.Mode == GameMode.Training ? BvnConfig.QiMax : 0f;
                IsAlive = true;
                WasKilledByBisha = false;
                ComboCount = 0;
                CurrentHurtDamage = 0;
            }
            Idle();
        }

        public void Idle()
        {
            DoingAction = FighterSpecialFrame.Idle;
            DoingAirAction = null;
            Action.ClearState();
            ActionState = FighterActionState.Normal;
            if (_replaceSkillInvulnFrames <= 0 && _explodeHitFrames <= 0)
                IsAllowBeHit = true;
            IsCross = false;
            IsApplyG = true;
            Visible = true;
            if (_explodeHitFrames <= 0) _isSteelBody = false;
            _ghostStepIng = false;
            _hasMoveTarget = false;
            _hurtFloorTouchCount = 0;
            _isHeavyDownAttack = false;
            _isBishaHit = false;
            _hurtBreakHit = false;
            ClearSpecialStatus();
            VecX = 0f;
            DampX = 0f;
            GoFrame(FighterSpecialFrame.Idle, true);
        }

        private void ClearSpecialStatus()
        {
            if (string.IsNullOrEmpty(_activeSpecialStatus)) return;
            _activeSpecialStatus = null;
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.SpecialStatusEnd, EntityId = EntityId });
        }

        public void GoFrame(string labelOrFrame, bool play = true)
        {
            if (ActiveMc == null) return;
            int frame = int.TryParse(labelOrFrame, out int number)
                ? BvnConfig.ClampI(number, 1, Math.Max(1, ActiveMc.FrameCount))
                : ActiveMc.GetLabelFrame(labelOrFrame);
            if (frame < 1) return;
            _frameRevision++;
            CurrentFrame = frame;
            Playing = play;
            _justHitIds.Clear();
            _hitEnemyOnce.Clear();
            // These poses persist until physics or input selects another action.
            switch (labelOrFrame)
            {
                case FighterSpecialFrame.Idle:
                case FighterSpecialFrame.Walk:
                case FighterSpecialFrame.Jump:
                case FighterSpecialFrame.JumpIng:
                case FighterSpecialFrame.Fall:
                case FighterSpecialFrame.Defense:
                case FighterSpecialFrame.Hurt:
                case FighterSpecialFrame.HurtFly:
                case FighterSpecialFrame.HurtFlyFall:
                case FighterSpecialFrame.HurtFlyTan:
                case FighterSpecialFrame.HurtFlyLie:
                    _loopLabel = labelOrFrame;
                    break;
                default:
                    _loopLabel = null;
                    break;
            }
        }

        public void SayIntro()
        {
            if (ActiveMc != null && ActiveMc.GetLabelFrame(FighterSpecialFrame.SayIntro) >= 1)
            {
                ActionState = FighterActionState.KaiChang;
                GoFrame(FighterSpecialFrame.SayIntro, true);
            }
            else
            {
                Idle();
            }
        }

        public void DoWin()
        {
            Action.ClearState();
            ActionState = FighterActionState.Win;
            if (ActiveMc != null && ActiveMc.GetLabelFrame(FighterSpecialFrame.Win) >= 1)
                GoFrame(FighterSpecialFrame.Win, true);
        }

        public void DoLose()
        {
            Action.ClearState();
            ActionState = FighterActionState.Lose;
            if (ActiveMc != null && ActiveMc.GetLabelFrame(FighterSpecialFrame.Lose) >= 1)
                GoFrame(FighterSpecialFrame.Lose, true);
        }

        public void AddQi(float v)
        {
            Qi = BvnConfig.ClampF(Qi + v, 0f, BvnConfig.QiMax);
        }

        public void UseQi(float v)
        {
            Qi = Math.Max(0f, Qi - v);
        }

        public void UseEnergy(float v)
        {
            if (v > Energy) EnergyOverLoad = true;
            Energy = Math.Max(0f, Energy - v);
            _energyCooldown = (int)(BvnConfig.EnergyUseCooldown * BvnConfig.FpsAnimate);
        }

        public void RenderLogic(InputSnapshot rawInput, bool controlsEnabled)
        {
            Input = rawInput;
            Input.BeginTick(in _prevInput);

            UpdateBuffTimers();
            Action.RenderCooldowns();

            // Red HP trail decay
            if (HpRedTrail > Hp)
                HpRedTrail = Math.Max(Hp, HpRedTrail - Math.Max(1.2f, (HpRedTrail - Hp) * 0.08f));
            else
                HpRedTrail = Hp;

            if (_justDefenseFrame > 0) _justDefenseFrame--;
            if (_dropFloorIgnoreFrames > 0) _dropFloorIgnoreFrames--;
            if (_steelTimer > 0 && --_steelTimer == 0) _isSteelBody = false;

            RenderPhysics();

            if (!IsAlive)
            {
                _prevInput = Input;
                return;
            }

            if (ActionState == FighterActionState.KaiChang || ActionState == FighterActionState.Win ||
                ActionState == FighterActionState.Lose)
            {
                _prevInput = Input;
                return;
            }

            if (_hasMoveTarget) RenderMoveTarget();

            if (_ghostStepIng)
            {
                _prevInput = Input;
                return;
            }

            if (controlsEnabled && (Action.IsHurting || Action.IsHurtFlying) && ActionState != FighterActionState.HurtDown)
            {
                if (TryRenderHurtBreak())
                {
                    _prevInput = Input;
                    return;
                }
            }

            if (Action.IsHurtFlying)
            {
                if (Y < _hurtYMin) _hurtYMin = Y;
                RenderHurtFlyingLogic();
            }
            else if (Action.IsHurting)
            {
                if (ActionState == FighterActionState.HurtDown && controlsEnabled &&
                    CurrentHurtDamage <= 240 && Energy >= BvnConfig.HurtDownJumpCost &&
                    (Input.JumpAction(ClassicMode) || Input.DashAction(ClassicMode)))
                {
                    DoHurtDownJump();
                }
            }
            else if (Action.IsDefenseHiting)
            {
                // waiting for defense stun frames
            }
            else if (controlsEnabled)
            {
                CheckActionTargets();
                if (IsInAir) RenderAirInput();
                else RenderFloorInput();
            }

            _prevInput = Input;
        }

        public void RenderAnimateTick()
        {
            RenderEnergyAndFzQi();
            if (_beHitGap > 0) _beHitGap--;
            if (_replaceSkillInvulnFrames > 0 && --_replaceSkillInvulnFrames == 0)
            {
                if (!Action.IsHurting && !Action.IsHurtFlying)
                    IsAllowBeHit = true;
            }

            if (_ghostStepIng)
            {
                if (--_ghostStepTimer <= 0)
                    EndGhostStep();
            }

            if (_explodeHitFrames > 0)
            {
                _explodeHitFrames--;
                if (_explodeHitFrames == 8)
                {
                    Idle();
                    IsAllowBeHit = false;
                    _isSteelBody = true;
                    _steelSuper = true;
                    _steelTimer = BvnConfig.ExplodeSteelFrames * 2;
                }
                else if (_explodeHitFrames == 0)
                {
                    _explodeHitVo = null;
                    if (!Action.IsHurting && !Action.IsHurtFlying)
                        IsAllowBeHit = true;
                }
            }

            if (ActiveMc == null || ActiveMc.Frames.Count == 0) return;

            if (Playing)
            {
                var cur = GetCurrentFrameData();
                if (cur != null)
                    foreach (int sid in cur.Sounds)
                        _engine.EmitSwfSound("Fighter", PackId, sid);

                int revision = _frameRevision;
                if (ActiveMc.FrameScripts.TryGetValue(CurrentFrame, out var stmts))
                    _vm.Execute(stmts, this);

                // A script may jump or replace the entire timeline (transformation).
                if (Playing && revision == _frameRevision)
                {
                    bool atEnd = CurrentFrame >= ActiveMc.FrameCount || CurrentFrame >= ActiveMc.Frames.Count;
                    bool nextBlock = !atEnd && ActiveMc.Frames[CurrentFrame].Labels.Count != 0;
                    if (_loopLabel != null && (atEnd || nextBlock))
                        CurrentFrame = Math.Max(1, ActiveMc.GetLabelFrame(_loopLabel));
                    else if (nextBlock && ActionState == FighterActionState.Normal && !Action.IsMoving)
                        Idle();
                    else if (!atEnd)
                        CurrentFrame++;
                    else if (Action.IsHurting || Action.IsDefensing || ActionState == FighterActionState.Win || ActionState == FighterActionState.Lose)
                        Stop();
                    else
                        Idle();
                }
            }

            // Stun & defense timers run on 30Hz/animate step matching FighterMcCtrl.renderAnimate
            if (Action.IsHurting && !Action.IsHurtFlying && ActionState != FighterActionState.HurtDownTan)
            {
                if (_hurtHoldFrame > 0) _hurtHoldFrame--;
                else if (ActionState == FighterActionState.HurtDown)
                {
                    if (_hurtDownTimer > 0) _hurtDownTimer--;
                    else RecoverFromHurtDown();
                }
                else
                {
                    ComboCount = 0;
                    CurrentHurtDamage = 0;
                    Idle();
                }
            }

            if (Action.IsDefenseHiting)
            {
                if (_defenseHoldFrame > 0) _defenseHoldFrame--;
                else if (Math.Abs(VecX) < 0.01f)
                {
                    Action.IsDefenseHiting = false;
                    if (!Input.Defense()) StopDefense();
                }
            }

            if (Action.IsDefensing && !Action.IsDefenseHiting && !Input.Defense())
                StopDefense();

            if (Action.IsJumping && !IsInAir)
                Action.IsJumping = false;
        }

        private void RenderPhysics()
        {
            float prevY = Y;
            float dx = VecX + Vec2X;
            float dy = VecY + Vec2Y;
            X += dx * BvnConfig.SpeedPlusDefault;
            Y += dy * BvnConfig.SpeedPlusDefault;

            ApplyDamping(ref VecX, DampX);
            ApplyDamping(ref VecY, IsApplyG && VecY < 0 && DampY <= 0f ? BvnConfig.JumpDamping : DampY);
            ApplyDamping(ref Vec2X, Damp2X);
            ApplyDamping(ref Vec2Y, Damp2Y);

            if (IsApplyG && !IsInAir && !IsStandingOnFloor()) IsInAir = true;
            // Falling speed is a displacement term, independent of authored movement.
            if (IsApplyG && IsInAir && VecY >= 0f)
            {
                GravityAcc = Math.Min(BvnConfig.Gravity, GravityAcc + BvnConfig.GravityAdd * BvnConfig.SpeedPlusDefault);
                Y += GravityAcc * BvnConfig.SpeedPlusDefault;
            }
            else GravityAcc = 0f;

            if (ActionState == FighterActionState.JumpIng && !_ghostStepIng && IsInAir)
            {
                if (VecY >= 0 && _loopLabel != FighterSpecialFrame.Fall && HasFrame(FighterSpecialFrame.Fall))
                    GoFrame(FighterSpecialFrame.Fall);
                else if (VecY > -JumpPower * 0.35f && VecY < 0 && _loopLabel == FighterSpecialFrame.Jump && HasFrame(FighterSpecialFrame.JumpIng))
                    GoFrame(FighterSpecialFrame.JumpIng);
            }

            // Floor landing & bottom bounds
            if (IsInAir && Y >= prevY && VecY >= 0f)
            {
                float landing = _engine.Map.PlayerBottom;
                if (_dropFloorIgnoreFrames <= 0)
                {
                    foreach (var fl in _engine.Map.Floors)
                    {
                        if (fl.Y < landing && fl.HitTest(X, prevY, Y)) landing = fl.Y;
                    }
                }
                if (Y >= landing) LandOnFloor(landing);
            }

            // Clamp arena walls to the intersection of map bounds and visible camera bounds
            float pad = 16f;
            float leftBound = _engine.Camera.StageRight > _engine.Camera.StageLeft
                ? Math.Max(_engine.Map.Left, _engine.Camera.StageLeft)
                : _engine.Map.Left;
            float rightBound = _engine.Camera.StageRight > _engine.Camera.StageLeft
                ? Math.Min(_engine.Map.Right, _engine.Camera.StageRight)
                : _engine.Map.Right;
            float minX = leftBound + pad;
            float maxX = rightBound - pad;
            if (X < minX) { X = minX; if (VecX < 0) VecX = 0; }
            if (X > maxX) { X = maxX; if (VecX > 0) VecX = 0; }
        }

        private bool IsStandingOnFloor()
        {
            if (Math.Abs(Y - _engine.Map.PlayerBottom) <= 2f) return true;
            foreach (var fl in _engine.Map.Floors)
            {
                if (X >= fl.XFrom && X <= fl.XTo && Math.Abs(Y - fl.Y) <= 2.5f) return true;
            }
            return false;
        }

        private void LandOnFloor(float floorY)
        {
            Y = floorY;
            IsInAir = false;
            GravityAcc = 0f;
            VecY = DampY = 0f;

            if (_ghostStepIng && _ghostStepType == 2)
            {
                EndGhostStep();
                return;
            }

            if (Action.IsHurtFlying)
            {
                OnHurtFlyTouchFloor();
                return;
            }

            Action.AirMove = true;
            Action.AirHitTimes = BvnConfig.AirHitTimesMax;
            Action.JumpTimes = BvnConfig.JumpTimesMax;
            if (!string.IsNullOrEmpty(Action.TouchFloor))
            {
                string act = Action.TouchFloor;
                bool brk = Action.TouchFloorBreakAct;
                Action.TouchFloor = null;
                Action.TouchFloorBreakAct = false;
                if (brk) DoAction(act, false);
                else GoFrame(act, true);
                return;
            }

            if (ActionState == FighterActionState.JumpIng)
            {
                _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "touch_floor", X = X, Y = Y, Direct = Direct });
                if (ActiveMc != null && ActiveMc.GetLabelFrame(FighterSpecialFrame.TouchFloor) >= 1)
                {
                    GoFrame(FighterSpecialFrame.TouchFloor, true);
                    ActionState = FighterActionState.Normal;
                }
                else
                {
                    Idle();
                }
            }
        }

        private void RenderFloorInput()
        {
            var opp = _engine.GetOpponent(this);

            // Cancel windows enabled during active attacks
            if (ActionState == FighterActionState.AttackIng || ActionState == FighterActionState.SkillIng ||
                ActionState == FighterActionState.JumpIng || ActionState == FighterActionState.DashIng)
            {
                if (!string.IsNullOrEmpty(Action.BishaSuper) && Qi >= 300 && Input.BishaSuper(ClassicMode))
                { UseQi(300); DoBisha(Action.BishaSuper, true); return; }
                if (!string.IsNullOrEmpty(Action.BishaUp) && Qi >= 100 && Input.BishaUp(ClassicMode))
                { UseQi(100); DoBisha(Action.BishaUp, false); return; }
                if (!string.IsNullOrEmpty(Action.Bisha) && Qi >= 100 && Input.Bisha(ClassicMode))
                { UseQi(100); DoBisha(Action.Bisha, false); return; }
                if (!string.IsNullOrEmpty(Action.Zhao3) && Input.Zhao3(ClassicMode)) { DoAction(Action.Zhao3); return; }
                if (!string.IsNullOrEmpty(Action.Zhao2) && Input.Zhao2(ClassicMode)) { DoAction(Action.Zhao2); return; }
                if (!string.IsNullOrEmpty(Action.Zhao1) && Input.Zhao1(ClassicMode)) { DoAction(Action.Zhao1); return; }
                if (!string.IsNullOrEmpty(Action.Skill2) && Input.Skill2(ClassicMode)) { DoAction(Action.Skill2); return; }
                if (!string.IsNullOrEmpty(Action.Skill1) && Input.Skill1(ClassicMode)) { DoAction(Action.Skill1); return; }
                if (!string.IsNullOrEmpty(Action.Attack) && Input.AttackNormal(ClassicMode)) { DoAction(Action.Attack); return; }
                if (Input.GhostStep(ClassicMode) && TryStartGhostStep(0)) return;
                if (Input.GhostJump(ClassicMode) && TryStartGhostStep(1)) return;
                if (!string.IsNullOrEmpty(Action.Dash) && Energy >= 15f && Input.DashAction(ClassicMode)) { UseEnergy(15f); DoDash(Action.Dash); return; }
                if (!string.IsNullOrEmpty(Action.JumpQuick) && Input.JumpQuick(ClassicMode)) { DoJump(); return; }
                return;
            }

            if (ActionState != FighterActionState.Normal && ActionState != FighterActionState.DefenseIng) return;

            string transform = Input.Down ? FighterSpecialFrame.BankaiS : Input.Up ? FighterSpecialFrame.BankaiW : FighterSpecialFrame.Bankai;
            if (Input.Wankai && !Input.PrevWankai && Qi >= BvnConfig.QiMax && HasFrame(transform))
            {
                Action.ClearState();
                VecX = 0f;
                UseQi(BvnConfig.QiMax);
                ActionState = FighterActionState.WanKaiIng;
                GoFrame(transform);
                return;
            }

            // Defense
            if (Input.Defense() && !Input.JumpDown(ClassicMode))
            {
                if (Input.GhostStep(ClassicMode))
                {
                    TryStartGhostStep(0);
                    return;
                }
                if (!Action.IsDefensing)
                {
                    FaceTarget(opp);
                    Action.IsDefensing = true;
                    ActionState = FighterActionState.DefenseIng;
                    _justDefenseFrame = BvnConfig.JustDefenseFrames;
                    VecX = 0f;
                    GoFrame(FighterSpecialFrame.Defense, true);
                }
                if (Input.BishaSuper(ClassicMode) && Qi >= 300 && HasFrame(FighterSpecialFrame.BishaSuper)) { StopDefense(); UseQi(300); DoBisha(FighterSpecialFrame.BishaSuper, true); }
                else if (Input.Skill1(ClassicMode)) { StopDefense(); DoAction(FighterSpecialFrame.Skill1); }
                else if (Input.Zhao2(ClassicMode)) { StopDefense(); DoAction(FighterSpecialFrame.Zhao2); }
                return;
            }

            if (Action.IsDefensing) StopDefense();

            // Assist call
            if (Input.Assist() && FzQi >= BvnConfig.FzQiMax && _engine.TryCallAssist(this))
            {
                FzQi = 0f;
                return;
            }

            // Drop down through one-way platform
            if (Input.JumpDown(ClassicMode) && Y < _engine.Map.PlayerBottom - 5f)
            {
                Input.JumpJustDownFrames = 0;
                _dropFloorIgnoreFrames = 8;
                Action.JumpTimes = 1;
                ActionState = FighterActionState.JumpIng;
                IsInAir = true;
                Y += 4f;
                VecY = 4f;
                GoFrame(FighterSpecialFrame.Fall, true);
                return;
            }

            // Face target on normal actions
            if (Input.MoveLeft()) { Direct = -1; }
            else if (Input.MoveRight()) { Direct = 1; }
            else FaceTarget(opp);

            // Bisha / Supers
            if (Input.BishaSuper(ClassicMode) && Qi >= 300 && HasFrame(FighterSpecialFrame.BishaSuper)) { UseQi(300); DoBisha(FighterSpecialFrame.BishaSuper, true); return; }
            if (Input.BishaUp(ClassicMode) && Qi >= 100 && HasFrame(FighterSpecialFrame.BishaUp)) { UseQi(100); DoBisha(FighterSpecialFrame.BishaUp, false); return; }
            if (Input.Bisha(ClassicMode) && Qi >= 100 && HasFrame(FighterSpecialFrame.Bisha)) { UseQi(100); DoBisha(FighterSpecialFrame.Bisha, false); return; }

            // Close catch
            if (opp != null && Math.Abs(opp.X - X) <= 55f && Math.Abs(opp.Y - Y) <= 45f && opp.IsAllowBeHit)
            {
                if (Input.Catch1() && HasFrame(FighterSpecialFrame.Catch1)) { FaceTarget(opp); DoAction(FighterSpecialFrame.Catch1); return; }
                if (Input.Catch2() && HasFrame(FighterSpecialFrame.Catch2)) { FaceTarget(opp); DoAction(FighterSpecialFrame.Catch2); return; }
            }

            // Specials / Attacks
            if (Input.Zhao3(ClassicMode) && HasFrame(FighterSpecialFrame.Zhao3)) { DoAction(FighterSpecialFrame.Zhao3); return; }
            if (Input.Zhao2(ClassicMode) && HasFrame(FighterSpecialFrame.Zhao2)) { DoAction(FighterSpecialFrame.Zhao2); return; }
            if (Input.Zhao1(ClassicMode) && HasFrame(FighterSpecialFrame.Zhao1)) { DoAction(FighterSpecialFrame.Zhao1); return; }
            if (Input.Skill2(ClassicMode) && HasFrame(FighterSpecialFrame.Skill2)) { DoAction(FighterSpecialFrame.Skill2); return; }
            if (Input.Skill1(ClassicMode) && HasFrame(FighterSpecialFrame.Skill1)) { DoAction(FighterSpecialFrame.Skill1); return; }
            if (Input.AttackNormal(ClassicMode) && HasFrame(FighterSpecialFrame.Attack1)) { DoAction(FighterSpecialFrame.Attack1); return; }

            // Ghost Jump (W+L) & Ghost Step (S+L) & Dash (L)
            if (Input.GhostJump(ClassicMode) && TryStartGhostStep(1))
                return;
            if (Input.GhostStep(ClassicMode) && TryStartGhostStep(0))
                return;
            if (Input.DashAction(ClassicMode) && Energy >= 15f && HasFrame(FighterSpecialFrame.Dash))
            {
                UseEnergy(15f);
                DoDash(FighterSpecialFrame.Dash);
                return;
            }

            // Jump
            if (Input.JumpAction(ClassicMode))
            {
                DoJump();
                return;
            }

            // Walk / Idle
            if (Input.MoveLeft() || Input.MoveRight())
            {
                VecX = GetEffectiveSpeed() * Direct;
                if (DoingAction != FighterSpecialFrame.Walk)
                {
                    DoingAction = FighterSpecialFrame.Walk;
                    Action.IsMoving = true;
                    GoFrame(FighterSpecialFrame.Walk, true);
                }
            }
            else if (Action.IsMoving)
            {
                VecX = 0f;
                Idle();
            }
        }

        private void RenderAirInput()
        {
            if (ActionState == FighterActionState.WanKaiIng || ActionState == FighterActionState.BishaSuperIng ||
                ActionState == FighterActionState.Freeze || ActionState == FighterActionState.DashIng) return;
            if (ActionState == FighterActionState.AttackIng || ActionState == FighterActionState.SkillIng ||
                ActionState == FighterActionState.BishaIng)
            {
                if (!string.IsNullOrEmpty(Action.BishaAir) && Qi >= 100 && Input.BishaAir(ClassicMode))
                { UseQi(100); DoBisha(Action.BishaAir, false); return; }
                if (!string.IsNullOrEmpty(Action.SkillAir) && Input.SkillAir(ClassicMode))
                { DoAction(Action.SkillAir, true); return; }
                if (!string.IsNullOrEmpty(Action.AttackAir) && Input.AttackAir(ClassicMode))
                { DoAction(Action.AttackAir, true); return; }
                if (Input.GhostJump(ClassicMode) && TryStartGhostStep(1)) return;
                if (Input.GhostJumpDown(ClassicMode) && TryStartGhostStep(2)) return;
                return;
            }

            if (Input.MoveLeft()) Direct = -1;
            else if (Input.MoveRight()) Direct = 1;

            if (Action.AirMove && (Input.MoveLeft() || Input.MoveRight()))
                VecX = GetEffectiveSpeed() * Direct;
            else if (Action.AirMove && !Action.IsDashing)
                VecX = 0f;

            if (Input.BishaAir(ClassicMode) && Qi >= 100 && HasFrame(FighterSpecialFrame.BishaAir))
            {
                UseQi(100);
                DoBisha(FighterSpecialFrame.BishaAir, false);
                return;
            }
            if (Input.SkillAir(ClassicMode) && Action.AirHitTimes > 0)
            {
                string label = Input.Up && HasFrame(FighterSpecialFrame.JumpSkillUp) ? FighterSpecialFrame.JumpSkillUp :
                    (Input.Down && HasFrame(FighterSpecialFrame.JumpSkillDown) ? FighterSpecialFrame.JumpSkillDown : FighterSpecialFrame.JumpSkill);
                if (HasFrame(label)) { Action.AirHitTimes--; DoAction(label, true); return; }
            }
            if (Input.AttackAir(ClassicMode) && Action.AirHitTimes > 0 && HasFrame(FighterSpecialFrame.JumpAttack))
            {
                Action.AirHitTimes--;
                DoAction(FighterSpecialFrame.JumpAttack, true);
                return;
            }
            if (Input.GhostJump(ClassicMode) && TryStartGhostStep(1))
                return;
            if (Input.GhostJumpDown(ClassicMode) && TryStartGhostStep(2))
                return;
            if (Input.DashAction(ClassicMode) && Action.AirMove && Energy >= 15f && HasFrame(FighterSpecialFrame.Dash))
            {
                UseEnergy(15f);
                Action.AirMove = false;
                DoDash(FighterSpecialFrame.Dash);
                return;
            }
            if (Input.JumpAction(ClassicMode) && !Input.PrevJump && Action.JumpTimes > 0)
            {
                Action.JumpTimes--;
                Input.JumpJustDownFrames = 0;
                DampY = BvnConfig.JumpDamping;
                VecY = -JumpPower;
                GravityAcc = 0f;
                ActionState = FighterActionState.JumpIng;
                _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "jump_air", X = X, Y = Y, Direct = Direct });
                GoFrame(HasFrame(FighterSpecialFrame.Jump) ? FighterSpecialFrame.Jump : FighterSpecialFrame.JumpStart, true);
            }
        }

        private void DoJump()
        {
            Action.IsJumping = true;
            Input.JumpJustDownFrames = 0;
            DampY = BvnConfig.JumpDamping;
            IsInAir = true;
            Action.JumpTimes = Math.Max(0, Action.JumpTimes - 1);
            Action.AirMove = true;
            Action.AirHitTimes = BvnConfig.AirHitTimesMax;
            VecY = -JumpPower;
            GravityAcc = 0f;
            DoingAction = FighterSpecialFrame.Jump;
            ActionState = FighterActionState.JumpIng;
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "jump", X = X, Y = Y, Direct = Direct });
            GoFrame(HasFrame(FighterSpecialFrame.Jump) ? FighterSpecialFrame.Jump : FighterSpecialFrame.JumpStart, true);
        }

        private void DoDash(string label)
        {
            Action.ClearState();
            Action.IsDashing = true;
            ActionState = FighterActionState.DashIng;
            DoingAction = label;
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = IsInAir ? "dash_air" : "dash", X = X, Y = Y, Direct = Direct });
            GoFrame(label, true);
        }

        private void DoBisha(string label, bool isSuper)
        {
            DoAction(label, IsInAir);
            Action.IsBisha = true;
            Action.IsBishaSuper = isSuper;
            ActionState = isSuper ? FighterActionState.BishaSuperIng : FighterActionState.BishaIng;
        }

        public void DoAction(string label, bool airAct = false)
        {
            if (string.IsNullOrEmpty(label) || !HasFrame(label)) return;
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.ShadowEnd, EntityId = EntityId });
            VecX = 0f; VecY = 0f;
            Action.IsMoving = false;
            Action.IsDefensing = false;
            Action.IsDashing = false;
            DoingAction = label;
            DoingAirAction = airAct ? label : null;
            Action.ClearAction();
            IsAllowBeHit = true;
            IsCross = false;
            IsApplyG = true;
            ActionState = FighterActionState.AttackIng;
            GoFrame(label, true);
        }

        public void BeHit(HitVo hitvo, FloatRect intersection)
        {
            if (!IsAlive || !IsAllowBeHit || hitvo == null) return;

            AddQi(Math.Min(BvnConfig.QiAddBeHitMax, hitvo.Power * BvnConfig.QiAddBeHitRate));
            bool facingAttacker = !hitvo.CheckDirect ||
                                  (X <= _engine.GetEntityX(hitvo.OwnerEntityId) && Direct == 1) ||
                                  (X >= _engine.GetEntityX(hitvo.OwnerEntityId) && Direct == -1);

            if (Action.IsDefensing && facingAttacker)
            {
                if (_justDefenseFrame > 0 && !hitvo.IsBreakDef)
                {
                    DoJustDefenseHit(hitvo, intersection);
                    return;
                }
                LoseHp((int)Math.Round(hitvo.GetDamage() * BvnConfig.DefenseLoseHpRate));
                if (!IsAlive) return;
                float cost = hitvo.IsBreakDef ? EnergyMax * BvnConfig.DefenseBreakEnergyRate : Math.Min(50, (int)(hitvo.GetDamage() * 0.2f));
                bool canBlock = Energy >= cost;
                UseEnergy(cost);
                if (canBlock) DoDefenseHit(hitvo, intersection);
                else DoBreakDefense(hitvo, intersection);
                return;
            }

            // SteelBody super armor
            if (_isSteelBody)
            {
                int steelDmg = Math.Max(1, (int)Math.Round(hitvo.GetDamage() * BvnConfig.SteelHurtHpPercent));
                WasKilledByBisha = hitvo.IsBisha;
                LoseHp(steelDmg);
                _beHitGap = hitvo.HurtType == FighterHurtType.HurtFly ? BvnConfig.SteelHurtDownGapFrame : BvnConfig.SteelHurtGapFrame;
                string steelId = (hitvo.HitType == HitType.Kan || hitvo.HitType == HitType.KanHeavy)
                    ? "steel_hit_kan"
                    : (hitvo.HitType == HitType.Magic || hitvo.HitType == HitType.MagicHeavy ||
                       hitvo.HitType == HitType.Fire || hitvo.HitType == HitType.Ice || hitvo.HitType == HitType.Electric)
                        ? "steel_hit_mfdj" : "steel_hit_qdj";
                _engine.EmitVisual(new VisualEvent
                {
                    Kind = VisualEventKind.SteelHit,
                    Id = steelId,
                    X = intersection.CenterX,
                    Y = intersection.CenterY,
                    HitType = hitvo.HitType
                });
                return;
            }

            bool heavyDown = hitvo.IsHeavy() && hitvo.HitY > 0f;
            if (hitvo.IsBisha) _isBishaHit = true;
            WasKilledByBisha = hitvo.IsBisha;
            Action.ClearState();
            IsAllowBeHit = true;
            _isSteelBody = false;
            int dmg = hitvo.GetDamage();
            LoseHp(dmg);

            _beHitGap = BvnConfig.HurtGapFrame;
            ComboCount++;
            CurrentHurtDamage += dmg;

            if (!IsAlive)
            {
                DoHurtFly(hitvo.HitX != 0 ? hitvo.HitX : 8f, hitvo.HitY != 0 ? hitvo.HitY : -6f, hitvo.OwnerDirect, heavyDown);
                return;
            }

            if (hitvo.HurtType == FighterHurtType.HurtFly || IsInAir)
            {
                float hx = hitvo.HitX != 0 ? hitvo.HitX : 4f;
                float hy = hitvo.HitY != 0 ? hitvo.HitY : (IsInAir ? -4f : -6f);
                DoHurtFly(hx, hy, hitvo.OwnerDirect, heavyDown);
            }
            else
            {
                Action.IsHurting = true;
                ActionState = FighterActionState.HurtIng;
                _hurtHoldFrame = Math.Max(BvnConfig.HurtGapFrame,
                    (int)Math.Round(hitvo.HurtTime * 0.001 * BvnConfig.FpsAnimate, MidpointRounding.AwayFromZero) + BvnConfig.HurtFrameOffset);
                VecX = hitvo.HitX * hitvo.OwnerDirect;
                DampX = BvnConfig.HurtDampingX;
                GoFrame(FighterSpecialFrame.Hurt, true);
                PlayHurtVoice(false);
            }

            // Persistent elemental status & tint offset
            if (hitvo.HitType == HitType.Fire)
                StartSpecialStatus("fire_ing", -255, -255, -255);
            else if (hitvo.HitType == HitType.Ice)
                StartSpecialStatus("ice_ing", 0, 0, 255);
            else if (hitvo.HitType == HitType.Electric)
                StartSpecialStatus("shock_ing", 50, -75, 255);

            // Emit hit sparks & hitstop
            _engine.EmitVisual(new VisualEvent
            {
                Kind = VisualEventKind.Effect,
                Id = "hit_" + (int)hitvo.HitType,
                X = intersection.CenterX,
                Y = intersection.CenterY,
                Direct = hitvo.OwnerDirect,
                HitType = hitvo.HitType,
                PowX = Math.Max(3f, Math.Abs(hitvo.HitX) * 0.6f),
                DurationMs = hitvo.IsHeavy() ? 400 : 80
            });
        }

        private void StartSpecialStatus(string effectId, int r, int g, int b)
        {
            _activeSpecialStatus = effectId;
            _engine.EmitVisual(new VisualEvent
            {
                Kind = VisualEventKind.SpecialStatusStart,
                Id = effectId,
                EntityId = EntityId,
                X = X,
                Y = Y,
                Direct = Direct,
                TintR = r,
                TintG = g,
                TintB = b
            });
        }

        private void DoJustDefenseHit(HitVo hitvo, FloatRect rect)
        {
            Action.IsDefenseHiting = true;
            _beHitGap = BvnConfig.DefenseGapFrame;
            _defenseHoldFrame = 2;
            VecX = hitvo.HitX * 0.35f * hitvo.OwnerDirect;
            DampX = BvnConfig.DefenseDampingX;
            _engine.EmitVisual(new VisualEvent
            {
                Kind = VisualEventKind.Effect,
                Id = "defense_" + (int)hitvo.HitType,
                X = rect.CenterX,
                Y = rect.CenterY,
                Direct = -Direct,
                HitType = hitvo.HitType,
                DefenseType = DefenseType
            });
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Shine, ColorRgb = 0xFFFFFF, Alpha = 0.25f });
        }

        private void DoDefenseHit(HitVo hitvo, FloatRect rect)
        {
            Action.IsDefenseHiting = true;
            bool down = hitvo.HurtType == FighterHurtType.HurtFly;
            _beHitGap = down ? BvnConfig.DefenseGapFrameDown : BvnConfig.DefenseGapFrame;
            _defenseHoldFrame = down ? BvnConfig.DefenseHoldFrameDown : BvnConfig.ClampI(
                (int)(hitvo.HurtTime * 0.001 * BvnConfig.FpsGame * 0.2), BvnConfig.DefenseHoldFrameMin, BvnConfig.DefenseHoldFrameMax);
            VecX = hitvo.HitX * hitvo.OwnerDirect;
            DampX = BvnConfig.DefenseDampingX;
            _engine.EmitVisual(new VisualEvent
            {
                Kind = VisualEventKind.Effect,
                Id = "defense_" + (int)hitvo.HitType,
                X = rect.CenterX,
                Y = rect.CenterY,
                Direct = -Direct,
                HitType = hitvo.HitType,
                DefenseType = DefenseType
            });
        }

        private void DoBreakDefense(HitVo hitvo, FloatRect rect)
        {
            LoseHp((int)Math.Round(hitvo.GetDamage() * 0.1f));
            if (!IsAlive) return;
            _beHitGap = hitvo.HurtType == FighterHurtType.HurtFly ? BvnConfig.BreakDefDownGapFrame : BvnConfig.BreakDefGapFrame;
            EnergyOverLoad = false;
            Action.ClearState();
            Action.IsHurting = true;
            _hurtHoldFrame = BvnConfig.BreakDefHoldFrame;
            ActionState = FighterActionState.HurtIng;
            VecX = BvnConfig.ClampF(hitvo.HitX, 5f, 10f) * hitvo.OwnerDirect;
            DampX = BvnConfig.HurtDampingX;
            GoFrame(FighterSpecialFrame.Hurt, true);
            _engine.EmitVisual(new VisualEvent
            {
                Kind = VisualEventKind.Effect,
                Id = "break_def",
                X = rect.CenterX,
                Y = rect.CenterY,
                Direct = Direct
            });
        }

        private void StopDefense()
        {
            Action.IsDefensing = false;
            Action.IsDefenseHiting = false;
            if (HasFrame(FighterSpecialFrame.DefenseResume))
            {
                GoFrame(FighterSpecialFrame.DefenseResume, true);
                ActionState = FighterActionState.Normal;
            }
            else
            {
                Idle();
            }
        }

        private void DoHurtFly(float hitx, float hity, int ownerDirect, bool heavyDown = false)
        {
            Action.ClearState();
            Action.IsHurting = true;
            Action.IsHurtFlying = true;
            ActionState = FighterActionState.HurtFlying;
            HurtFlyState = FighterHurtFlyType.HurtFlyIng;
            _hurtYMin = Y;
            _hurtFloorTouchCount = 0;
            _isHeavyDownAttack = heavyDown;
            VecX = hitx * ownerDirect;
            VecY = hity <= 0 ? hity : -5f;
            DampX = 0f; DampY = BvnConfig.HurtDampingY;
            IsApplyG = true;
            IsInAir = true;
            GoFrame(HasFrame(FighterSpecialFrame.HurtFly) ? FighterSpecialFrame.HurtFly : FighterSpecialFrame.Hurt, true);
            PlayHurtVoice(true);
        }

        private void RenderHurtFlyingLogic()
        {
            if ((HurtFlyState == FighterHurtFlyType.HurtFlyIng || HurtFlyState == FighterHurtFlyType.HurtFlyTan) &&
                (VecY > 0f || GravityAcc > 0f) && HasFrame(FighterSpecialFrame.HurtFlyFall))
            {
                HurtFlyState = FighterHurtFlyType.HurtFlyFall;
                GoFrame(FighterSpecialFrame.HurtFlyFall, true);
            }
        }

        private void OnHurtFlyTouchFloor()
        {
            ClearSpecialStatus();
            if (_isHeavyDownAttack)
            {
                _isHeavyDownAttack = false;
                VecY = 0f;
                DampX = BvnConfig.HitFloorDampingXHeavy;
                Action.IsHurtFlying = false;
                Action.IsHurting = true;
                Action.IsHurtDown = true;
                HurtFlyState = FighterHurtFlyType.HurtFlyLie;
                ActionState = FighterActionState.HurtDown;
                _hurtDownTimer = IsAlive ? BvnConfig.HitDownFrameHeavy : 99999;
                if (HasFrame(FighterSpecialFrame.HurtFlyLie))
                    GoFrame(FighterSpecialFrame.HurtFlyLie, true);
                else if (HasFrame(FighterSpecialFrame.HurtFlyTan))
                    GoFrame(FighterSpecialFrame.HurtFlyTan, true);
                else
                    GoFrame(FighterSpecialFrame.Hurt, true);
                _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "hit_floor_heavy", X = X, Y = Y, Direct = Direct });
                _engine.TriggerCameraShake(0f, 5f, 12);
                return;
            }

            if (_hurtFloorTouchCount == 0)
            {
                _hurtFloorTouchCount = 1;
                float bounceVel = BvnConfig.ClampF((Y - _hurtYMin) * 0.04f, BvnConfig.HitFloorTanYMin, BvnConfig.HitFloorTanYMax);
                VecY = -bounceVel;
                DampY = BvnConfig.HurtDampingY;
                DampX = 0.2f;
                IsInAir = true;
                IsApplyG = true;
                Action.IsHurtFlying = true;
                Action.IsHurting = true;
                HurtFlyState = FighterHurtFlyType.HurtFlyTan;
                ActionState = FighterActionState.HurtDownTan;
                if (HasFrame(FighterSpecialFrame.HurtFlyTan))
                    GoFrame(FighterSpecialFrame.HurtFlyTan, true);
                else
                    GoFrame(FighterSpecialFrame.Hurt, true);
                _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "hit_floor_low", X = X, Y = Y, Direct = Direct });
                return;
            }

            _hurtFloorTouchCount = 2;
            VecY = 0f;
            DampX = BvnConfig.HitFloorDampingX;
            Action.IsHurtFlying = false;
            Action.IsHurting = true;
            Action.IsHurtDown = true;
            HurtFlyState = FighterHurtFlyType.HurtFlyLie;
            ActionState = FighterActionState.HurtDown;
            _hurtDownTimer = IsAlive ? BvnConfig.HitDownFrame : 99999;
            if (HasFrame(FighterSpecialFrame.HurtFlyLie))
                GoFrame(FighterSpecialFrame.HurtFlyLie, true);
            else if (HasFrame(FighterSpecialFrame.HurtFlyTan))
                GoFrame(FighterSpecialFrame.HurtFlyTan, true);
            else
                GoFrame(FighterSpecialFrame.Hurt, true);
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "hit_floor", X = X, Y = Y, Direct = Direct });
        }

        private void RecoverFromHurtDown()
        {
            if (!IsAlive) return;
            HurtFlyState = FighterHurtFlyType.NoHurtFly;
            _hurtFloorTouchCount = 0;
            _isHeavyDownAttack = false;
            ComboCount = 0;
            CurrentHurtDamage = 0;
            Idle();
        }

        private void DoHurtDownJump()
        {
            UseEnergy(BvnConfig.HurtDownJumpCost);
            HurtFlyState = FighterHurtFlyType.NoHurtFly;
            _hurtFloorTouchCount = 0;
            _isHeavyDownAttack = false;
            IsAllowBeHit = false;
            Action.ClearState();
            VecX = Direct * -6f;
            VecY = -8f;
            DampY = BvnConfig.JumpDamping;
            IsInAir = true;
            if (HasFrame(FighterSpecialFrame.HurtDownJump))
                DoAction(FighterSpecialFrame.HurtDownJump, true);
            else
                Idle();
        }

        private bool TryRenderHurtBreak()
        {
            if (!Input.Special || Input.PrevSpecial) return false;
            if (_isBishaHit || _hurtBreakHit || CurrentHurtDamage > 210) return false;
            if (Qi < 100f || EnergyOverLoad || Energy < 50f) return false;

            _hurtBreakHit = true;
            UseQi(100f);
            UseEnergy(100f);
            if (Variant != null && Variant.ComicType == 1)
                DoReplaceSkill();
            else
                DoEnergyExplode();
            return true;
        }

        private bool TryStartGhostStep(int type)
        {
            if (Qi < BvnConfig.GhostStepQiCost || EnergyOverLoad || Energy < BvnConfig.GhostStepEnergyCost)
                return false;

            UseQi(BvnConfig.GhostStepQiCost);
            UseEnergy(BvnConfig.GhostStepEnergyCost);
            Action.ClearState();
            FaceTarget(_engine.GetOpponent(this));

            _ghostStepIng = true;
            _ghostStepType = type;
            _ghostStepTimer = BvnConfig.GhostStepAnimateFrames;
            IsAllowBeHit = false;
            IsCross = true;
            IsApplyG = false;
            DampX = 0f;
            DampY = 0f;

            if (type == 0)
            {
                VecX = 8f * Direct;
                VecY = 0f;
                ActionState = FighterActionState.DashIng;
                GoFrame(HasFrame(FighterSpecialFrame.Dash) ? FighterSpecialFrame.Dash : FighterSpecialFrame.Walk, true);
            }
            else if (type == 1)
            {
                _ghostJumpRestoreVecY = VecY;
                Action.JumpTimes = Math.Max(0, Action.JumpTimes - 1);
                VecX = 0f;
                VecY = -12f;
                DampY = 0.1f;
                IsInAir = true;
                ActionState = FighterActionState.JumpIng;
                GoFrame(HasFrame(FighterSpecialFrame.Jump) ? FighterSpecialFrame.Jump : FighterSpecialFrame.JumpStart, true);
            }
            else
            {
                VecX = 0f;
                VecY = 15f;
                IsInAir = true;
                ActionState = FighterActionState.JumpIng;
                GoFrame(HasFrame(FighterSpecialFrame.Fall) ? FighterSpecialFrame.Fall : FighterSpecialFrame.Jump, true);
            }

            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "ghost_step", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.ShadowStart, EntityId = EntityId, ColorRgb = 0x88CCFF });
            return true;
        }

        private void EndGhostStep()
        {
            _ghostStepIng = false;
            IsCross = false;
            IsApplyG = true;
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.ShadowEnd, EntityId = EntityId });
            if (_ghostStepType == 1)
            {
                VecX = 0f;
                VecY = _ghostJumpRestoreVecY;
                DampX = 0f;
                DampY = -_ghostJumpRestoreVecY / 10f;
                Action.AirMove = true;
                IsAllowBeHit = true;
                ActionState = FighterActionState.JumpIng;
                GoFrame(HasFrame(FighterSpecialFrame.Jump) ? FighterSpecialFrame.Jump : FighterSpecialFrame.JumpStart, true);
            }
            else
            {
                Idle();
            }
        }

        private void DoReplaceSkill()
        {
            float oldX = X;
            float oldY = Y;
            var opp = _engine.GetOpponent(this);
            Action.ClearState();
            HurtFlyState = FighterHurtFlyType.NoHurtFly;
            _isBishaHit = false;
            _hurtBreakHit = false;
            ClearSpecialStatus();
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "replaceSp", EntityId = EntityId, X = oldX, Y = oldY, Direct = Direct });
            if (opp != null)
            {
                X = BvnConfig.ClampF(opp.X - opp.Direct * 70f, _engine.Map.Left + 25f, _engine.Map.Right - 25f);
                Y = opp.Y - 20f;
                Direct = opp.Direct;
                IsInAir = Y < _engine.Map.PlayerBottom - 2f;
            }
            else
            {
                X = BvnConfig.ClampF(X + 250f * Direct, _engine.Map.Left + 25f, _engine.Map.Right - 25f);
            }
            VecX = 0; VecY = 0;
            _hurtHoldFrame = 0;
            ComboCount = 0;
            CurrentHurtDamage = 0;
            _replaceSkillInvulnFrames = BvnConfig.ReplaceSkillInvulnFrames;
            Idle();
            IsAllowBeHit = false;
            _engine.StartBlackBackPause(EntityId, BvnConfig.ReplaceSkillPauseFrames, "replaceSp2", X, Y, Direct);
        }

        private void DoEnergyExplode()
        {
            Action.ClearState();
            ActionState = FighterActionState.Normal;
            HurtFlyState = FighterHurtFlyType.NoHurtFly;
            _isBishaHit = false;
            _hurtBreakHit = false;
            ClearSpecialStatus();
            VecX = 0f;
            VecY = 0f;
            DampX = 0f;
            DampY = 0f;
            _hurtHoldFrame = 0;
            ComboCount = 0;
            CurrentHurtDamage = 0;
            IsAllowBeHit = false;
            _isSteelBody = true;
            _steelSuper = true;
            _steelTimer = BvnConfig.ExplodeSteelFrames * 2;
            _explodeHitFrames = BvnConfig.ExplodeHitFrames;
            _explodeHitVo = new HitVo
            {
                Id = "energy_explode",
                OwnerEntityId = EntityId,
                OwnerDirect = Direct,
                Power = 50f,
                HitX = 15f,
                HitY = -6f,
                HitType = HitType.MagicHeavy,
                HurtType = FighterHurtType.HurtFly,
                HurtTime = 400,
                CheckDirect = false
            };
            _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "explodeSp", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
            _engine.StartBlackBackPause(EntityId, BvnConfig.ExplodePauseFrames, "explodeSp2", X, Y, Direct);
        }

        public void LoseHp(int amount)
        {
            if (!IsAlive || !_engine.AllowLoseHp) return;
            float dr = BvnConfig.ClampF(2f - DefenseRate, 0.1f, 1f);
            int actual = Math.Max(0, (int)Math.Round(amount * dr));
            Hp = Math.Max(0f, Hp - actual);
            if (Hp <= 0f)
            {
                IsAlive = false;
                ActionState = FighterActionState.Dead;
                PlayDieVoice();
                _engine.OnFighterDied(this);
            }
        }

        private void CheckActionTargets()
        {
            if (string.IsNullOrEmpty(Action.HitTarget) || string.IsNullOrEmpty(Action.HitTargetChecker)) return;
            var fd = GetCurrentFrameData();
            if (fd == null || !fd.Checks.TryGetValue(Action.HitTargetChecker, out var rect)) return;
            var worldRect = rect.Transform(X, Y, Direct);
            if (_engine.CheckAnyEnemyBodyOverlap(TeamId, worldRect))
            {
                string next = Action.HitTarget;
                Action.HitTarget = null;
                Action.HitTargetChecker = null;
                GoFrame(next, true);
            }
        }

        private void RenderMoveTarget()
        {
            var opp = _engine.GetOpponent(this);
            if (opp == null || !opp.IsAllowBeHit) { _hasMoveTarget = false; return; }

            float targetX = X + _moveTargetOffX * Direct;
            float targetY = Y + _moveTargetOffY;
            if (!string.IsNullOrEmpty(_moveTargetFollowMc))
            {
                var fd = GetCurrentFrameData();
                if (fd != null && fd.Checks.TryGetValue(_moveTargetFollowMc, out var mr))
                {
                    var wr = mr.Transform(X, Y, Direct);
                    targetX = wr.CenterX;
                    targetY = wr.CenterY;
                }
            }
            if (_moveTargetSpeedX <= 0f && _moveTargetSpeedY <= 0f)
            {
                opp.X = targetX;
                opp.Y = targetY;
            }
            else
            {
                float sx = _moveTargetSpeedX > 0f ? _moveTargetSpeedX : 12f;
                float sy = _moveTargetSpeedY > 0f ? _moveTargetSpeedY : 12f;
                if (Math.Abs(targetX - opp.X) <= sx) opp.X = targetX;
                else opp.X += Math.Sign(targetX - opp.X) * sx;
                if (Math.Abs(targetY - opp.Y) <= sy) opp.Y = targetY;
                else opp.Y += Math.Sign(targetY - opp.Y) * sy;
            }
        }

        private void RenderEnergyAndFzQi()
        {
            if (_energyCooldown > 0) _energyCooldown--;
            else if (Energy < EnergyMax)
            {
                float add = EnergyOverLoad ? BvnConfig.EnergyAddOverload :
                    (Action.IsDefensing ? BvnConfig.EnergyAddDefense :
                    (Action.IsAttacking ? BvnConfig.EnergyAddAttacking : BvnConfig.EnergyAddNormal));
                Energy = Math.Min(EnergyMax, Energy + add);
                if (EnergyOverLoad && Energy > BvnConfig.EnergyOverloadResume)
                    EnergyOverLoad = false;
            }
            if (FzQi < BvnConfig.FzQiMax)
                FzQi = Math.Min(BvnConfig.FzQiMax, FzQi + BvnConfig.FzQiAddRate);
        }

        private void UpdateBuffTimers()
        {
            if (_atkBuffFrames > 0 && --_atkBuffFrames == 0)
            {
                AttackRate = 1f;
                _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BuffAuraEnd, Id = "buff_power", EntityId = EntityId });
            }
            if (_defBuffFrames > 0 && --_defBuffFrames == 0)
            {
                DefenseRate = 1f;
                _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BuffAuraEnd, Id = "buff_defense", EntityId = EntityId });
            }
            if (_spdBuffFrames > 0 && --_spdBuffFrames == 0)
            {
                SpeedBuffMult = 1f;
                _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BuffAuraEnd, Id = "buff_speed", EntityId = EntityId });
            }
        }

        private void ApplyDamping(ref float vel, float damp)
        {
            if (damp <= 0f || vel == 0f) return;
            if (Math.Abs(vel) <= damp) vel = 0f;
            else vel -= Math.Sign(vel) * damp;
        }

        public float GetEffectiveSpeed() => Speed * SpeedBuffMult;
        public bool HasFrame(string label) => ActiveMc != null && ActiveMc.GetLabelFrame(label) >= 1;

        public void FaceTarget(FighterEntity target)
        {
            if (target == null) return;
            Direct = target.X >= X ? 1 : -1;
        }

        public void NotifyHitConnected(HitVo hit)
        {
            if (!hit.IsBisha) AddQi(Math.Min(BvnConfig.QiAddHitMax, hit.Power * BvnConfig.QiAddHitRate));
            if (string.IsNullOrEmpty(hit.Id)) return;
            _justHitIds.Add(hit.Id);
            _hitEnemyOnce.Add(hit.Id);
        }

        private void PlayHurtVoice(bool fly)
        {
            var pool = fly && Variant?.HurtFlySounds?.Count > 0 ? Variant.HurtFlySounds : Variant?.HurtSounds;
            if (pool != null && pool.Count > 0)
            {
                string sym = pool[Math.Abs(EntityId + CurrentFrame) % pool.Count];
                _engine.EmitAudio(new AudioEvent { PackKind = "Fighter", PackId = PackId, ClipName = ResolveSoundSym(sym) });
            }
            else if (Bundle.SoundSymbols.ContainsKey("snd_hurt1"))
            {
                _engine.EmitAudio(new AudioEvent { PackKind = "Fighter", PackId = PackId, ClipName = ResolveSoundSym("snd_hurt1") });
            }
        }

        private void PlayDieVoice()
        {
            if (Variant?.DieSounds?.Count > 0)
                _engine.EmitAudio(new AudioEvent { PackKind = "Fighter", PackId = PackId, ClipName = ResolveSoundSym(Variant.DieSounds[0]) });
            else if (Bundle.SoundSymbols.ContainsKey("snd_die"))
                _engine.EmitAudio(new AudioEvent { PackKind = "Fighter", PackId = PackId, ClipName = ResolveSoundSym("snd_die") });
        }

        private string ResolveSoundSym(string sym) =>
            Bundle.SoundSymbols.TryGetValue(sym, out var mapped) ? mapped : sym;

        public void CollectActiveHits(List<HitVo> dest)
        {
            if (!IsAlive) return;
            if (_explodeHitFrames > 0 && _explodeHitFrames < 8 && _explodeHitVo != null)
            {
                var ev = _explodeHitVo.Clone();
                ev.OwnerEntityId = EntityId;
                ev.OwnerDirect = Direct;
                ev.PowerRate *= AttackRate;
                ev.CurrentRect = new FloatRect(X - 100f, Y - 200f, 200f, 210f);
                dest.Add(ev);
            }
            var fd = GetCurrentFrameData();
            if (fd == null || fd.Hits.Count == 0) return;
            foreach (var kv in fd.Hits)
            {
                var r = kv.Value.Transform(X, Y, Direct);
                if (r.IsEmpty) continue;
                var template = HitModel?.GetHitVoByDisplayName(kv.Key);
                var vo = template != null ? template.Clone() : new HitVo { Id = kv.Key, Power = 25, HitType = HitType.Da, HitX = 3, HurtTime = 350 };
                vo.OwnerEntityId = EntityId;
                vo.OwnerDirect = Direct;
                vo.OwnerTag = kv.Key;
                vo.PowerRate *= AttackRate;
                vo.IsBisha = Action.IsBisha || Action.IsBishaSuper;
                vo.CurrentRect = r;
                dest.Add(vo);
            }
        }

        public void SetTimelineProperty(string prop, object val)
        {
            if (prop == "speed") Speed = JsonMini.ToFloat(val, Speed);
            else if (prop == "jumpPower") JumpPower = JsonMini.ToFloat(val, JumpPower);
            else if (prop == "heavy") Heavy = JsonMini.ToFloat(val, Heavy);
            else if (prop == "defenseType") DefenseType = (FighterDefenseType)JsonMini.ToInt(val);
            else if (prop == "visible") Visible = JsonMini.ToBool(val, true);
        }

        // ---------------- ITimelineHost Implementation ----------------
        public void Stop() { Playing = false; }
        public void Play() { Playing = true; }

        public void GotoAndPlay(string frameOrLabel) => GoFrame(frameOrLabel, true);
        public void GotoAndStop(string frameOrLabel) => GoFrame(frameOrLabel, false);

        public object ResolveMember(string name)
        {
            switch (name)
            {
                case "parent":
                case "this":
                case "$mc_ctrler":
                case "$fighter_ctrler":
                case "$effect_ctrler":
                case "target":
                    return name == "target" ? (object)_engine.GetOpponent(this) : this;
                case "visible":
                    return Visible;
                case "energy":
                    return Energy;
                case "energyOverLoad":
                    return EnergyOverLoad;
                case "hp":
                    return Hp;
                case "hpMax":
                    return HpMax;
                case "qi":
                    return Qi;
                case "x":
                    return X;
                case "y":
                    return Y;
                case "direct":
                    return Direct;
                case "isInAir":
                    return IsInAir;
                case "isAllowBeHit":
                    return IsAllowBeHit;
                case "beHit":
                    return Action.IsHurting;
                case "speed":
                    return Speed;
                case "jumpPower":
                    return JumpPower;
                case "heavy":
                    return Heavy;
                case "defenseType":
                    return (int)DefenseType;
            }
            return _mcProxyTag;
        }

        public object CallMethod(string m, List<object> args)
        {
            string S(int idx, string def = null) => args.Count > idx && args[idx] != null ? Convert.ToString(args[idx]) : def;
            float F(int idx, float def = 0f) => args.Count > idx ? JsonMini.ToFloat(args[idx], def) : def;
            bool B(int idx, bool def = false) => args.Count > idx ? JsonMini.ToBool(args[idx], def) : def;
            int I(int idx, int def = 0) => args.Count > idx ? JsonMini.ToInt(args[idx], def) : def;

            switch (m)
            {
                // $mc_ctrler
                case "idle": Idle(); return null;
                case "loop": if (HasFrame(S(0))) GoFrame(S(0)); return null;
                case "stop": Stop(); return null;
                case "gotoAndPlay": GotoAndPlay(S(0)); return null;
                case "gotoAndStop": GotoAndStop(S(0)); return null;
                case "endAct":
                    Action.ClearAction();
                    ActionState = FighterActionState.Freeze;
                    _hasMoveTarget = false;
                    _isSteelBody = false;
                    return null;
                case "isApplyG": IsApplyG = B(0, true); return null;
                case "move":
                {
                    float mx = F(0); float my = F(1);
                    if (Math.Abs(mx) < 1e-4f && Math.Abs(my) < 1e-4f) { VecX = 0f; VecY = 0f; }
                    else { if (IsInAir && mx != 0f) Action.AirMove = false; VecX = mx * Direct; VecY = my; }
                    return null;
                }
                case "movePercent":
                {
                    float mx = Speed * F(0); float my = Speed * F(1);
                    if (Math.Abs(mx) < 1e-4f && Math.Abs(my) < 1e-4f) { VecX = 0f; VecY = 0f; }
                    else { if (IsInAir && mx != 0f) Action.AirMove = false; VecX = mx * Direct; VecY = my; }
                    return null;
                }
                case "stopMove": VecX = 0f; VecY = 0f; return null;
                case "damping": DampX = F(0); DampY = F(1); return null;
                case "dampingPercent": DampX = Speed * F(0); DampY = Speed * F(1); return null;
                case "dash": Action.IsDashing = true; VecX = Speed * F(0, 2.5f) * Direct; return null;
                case "dashStop": Action.IsDashing = false; VecX = 0f; return null;
                case "addQi": AddQi(F(0)); return null;
                case "beHit": return null;
                case "hurtFly":
                    VecX = F(0) * Direct; VecY = F(1); Action.IsHurtFlying = true; ActionState = FighterActionState.HurtFlying; return null;
                case "justHitToPlay":
                {
                    string hid = S(0);
                    string frm = S(1);
                    bool noIdle = B(2);
                    if (_justHitIds.Contains(hid) || _hitEnemyOnce.Contains(hid)) GoFrame(frm, true);
                    else if (noIdle) Idle();
                    return null;
                }
                case "getAttacker": return _engine.FindAttackerHost(TeamId, S(0));
                case "moveTarget":
                {
                    var d = args.Count > 0 ? args[0] as Dictionary<string, object> : null;
                    if (d == null) { _hasMoveTarget = false; return null; }
                    _hasMoveTarget = true;
                    _moveTargetOffX = JsonMini.GetFloat(d, "x");
                    _moveTargetOffY = JsonMini.GetFloat(d, "y");
                    _moveTargetFollowMc = JsonMini.GetString(d, "followmc", null);
                    _moveTargetSpeedX = _moveTargetSpeedY = 0f;
                    if (d.TryGetValue("speed", out var spObj))
                    {
                        if (spObj is Dictionary<string, object> sd)
                        { _moveTargetSpeedX = JsonMini.GetFloat(sd, "x"); _moveTargetSpeedY = JsonMini.GetFloat(sd, "y"); }
                        else
                        { _moveTargetSpeedX = _moveTargetSpeedY = JsonMini.ToFloat(spObj); }
                    }
                    return null;
                }
                case "setTouchFloor": Action.TouchFloor = S(0); Action.TouchFloorBreakAct = B(1); return null;
                case "setWankai":
                    if (HasFrame(FighterSpecialFrame.Bankai)) Action.WaiKai = FighterSpecialFrame.Bankai;
                    if (HasFrame(FighterSpecialFrame.BankaiW)) Action.WaiKaiW = FighterSpecialFrame.BankaiW;
                    if (HasFrame(FighterSpecialFrame.BankaiS)) Action.WaiKaiS = FighterSpecialFrame.BankaiS;
                    return null;
                case "setHitTarget": Action.HitTargetChecker = S(0); Action.HitTarget = S(1); return null;
                case "setHurtAction": Action.HurtAction = S(0); ActionState = FighterActionState.HurtActIng; return null;
                case "setAirMove": Action.AirMove = B(0); return null;
                case "setAttack": Action.Attack = S(0, FighterSpecialFrame.Attack1); return null;
                case "setSkill1": Action.Skill1 = S(0, FighterSpecialFrame.Skill1); return null;
                case "setSkill2": Action.Skill2 = S(0, FighterSpecialFrame.Skill2); return null;
                case "setZhao1": Action.Zhao1 = S(0, FighterSpecialFrame.Zhao1); return null;
                case "setZhao2": Action.Zhao2 = S(0, FighterSpecialFrame.Zhao2); return null;
                case "setZhao3": Action.Zhao3 = S(0, FighterSpecialFrame.Zhao3); return null;
                case "setDash": Action.Dash = S(0, FighterSpecialFrame.Dash); return null;
                case "setJump": Action.Jump = S(0, FighterSpecialFrame.Jump); return null;
                case "setJumpQuick": Action.JumpQuick = S(0, FighterSpecialFrame.Jump); return null;
                case "setBisha": Action.Bisha = S(0, FighterSpecialFrame.Bisha); return null;
                case "setBishaUP": Action.BishaUp = S(0, FighterSpecialFrame.BishaUp); return null;
                case "setBishaSUPER": Action.BishaSuper = S(0, FighterSpecialFrame.BishaSuper); return null;
                case "setAttackAIR": Action.AttackAir = S(0, FighterSpecialFrame.JumpAttack); return null;
                case "setSkillAIR": Action.SkillAir = S(0, FighterSpecialFrame.JumpSkill); return null;
                case "setBishaAIR": Action.BishaAir = S(0, FighterSpecialFrame.BishaAir); return null;
                case "setMove":
                case "setMoveLeft":
                case "setMoveRight":
                    Action.IsMoving = true;
                    return null;
                case "setDefense":
                    Action.IsDefensing = true;
                    return null;
                case "setJumpDown":
                    if (IsInAir) _dropFloorIgnoreFrames = Math.Max(_dropFloorIgnoreFrames, 12);
                    return null;
                case "setCatch1":
                    Action.Catch1 = S(0, FighterSpecialFrame.Catch1);
                    return null;
                case "setCatch2":
                    Action.Catch2 = S(0, FighterSpecialFrame.Catch2);
                    return null;
                case "setAllAct":
                    Action.Attack = FighterSpecialFrame.Attack1;
                    Action.Skill1 = FighterSpecialFrame.Skill1;
                    Action.Skill2 = FighterSpecialFrame.Skill2;
                    Action.Zhao1 = FighterSpecialFrame.Zhao1;
                    Action.Zhao2 = FighterSpecialFrame.Zhao2;
                    Action.Zhao3 = FighterSpecialFrame.Zhao3;
                    Action.Dash = FighterSpecialFrame.Dash;
                    Action.Jump = FighterSpecialFrame.Jump;
                    Action.Bisha = FighterSpecialFrame.Bisha;
                    Action.BishaUp = FighterSpecialFrame.BishaUp;
                    Action.BishaSuper = FighterSpecialFrame.BishaSuper;
                    Action.Catch1 = FighterSpecialFrame.Catch1;
                    Action.Catch2 = FighterSpecialFrame.Catch2;
                    if (HasFrame(FighterSpecialFrame.Bankai)) Action.WaiKai = FighterSpecialFrame.Bankai;
                    return null;
                case "setAirAllAct":
                    Action.AttackAir = FighterSpecialFrame.JumpAttack;
                    Action.SkillAir = FighterSpecialFrame.JumpSkill;
                    Action.BishaAir = FighterSpecialFrame.BishaAir;
                    Action.AirMove = true;
                    return null;
                case "moveMC":
                    X = BvnConfig.ClampF(X + F(0) * Direct, _engine.Map.Left + 16f, _engine.Map.Right - 16f);
                    Y = Math.Min(_engine.Map.PlayerBottom, Y + F(1));
                    return null;
                case "touchFloor":
                    return !IsInAir;
                case "getCurAction":
                    return DoingAction ?? FighterSpecialFrame.Idle;
                case "setSteelBody":
                    _isSteelBody = B(0, true);
                    _steelSuper = B(1, false);
                    _steelTimer = I(2, 0) * 2;
                    if (_isSteelBody)
                    {
                        IsGlowActive = true;
                        GlowColorRgb = _steelSuper ? 0xFFFF00 : 0xFFFFFF;
                        _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.GlowStart, EntityId = EntityId, ColorRgb = GlowColorRgb });
                    }
                    else
                    {
                        IsGlowActive = false;
                        _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.GlowEnd, EntityId = EntityId });
                    }
                    return null;
                case "startGlow":
                    IsGlowActive = true;
                    GlowColorRgb = I(0, 0xFFFFFF);
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.GlowStart, EntityId = EntityId, ColorRgb = GlowColorRgb });
                    return null;
                case "endGlow":
                    IsGlowActive = false;
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.GlowEnd, EntityId = EntityId });
                    return null;
                case "fire":
                {
                    string child = S(0);
                    var p = args.Count > 1 ? args[1] as Dictionary<string, object> : null;
                    _engine.SpawnChild(this, child, X, Y, Direct, child, p, true);
                    return null;
                }
                case "addAttacker":
                {
                    string child = S(0);
                    var p = args.Count > 1 ? args[1] as Dictionary<string, object> : null;
                    _engine.SpawnChild(this, child, X, Y, Direct, child, p, false);
                    return null;
                }

                // $fighter_ctrler
                case "setCross": IsCross = B(0); return null;
                case "setDirectToTarget": FaceTarget(_engine.GetOpponent(this)); return null;
                case "moveOnce":
                    X = BvnConfig.ClampF(X + F(0) * Direct, _engine.Map.Left + 16f, _engine.Map.Right - 16f);
                    Y = Math.Min(_engine.Map.PlayerBottom, Y + F(1));
                    return null;
                case "moveToTarget":
                {
                    var opp = _engine.GetOpponent(this);
                    if (opp != null)
                    {
                        X = BvnConfig.ClampF(opp.X + F(0) * Direct, _engine.Map.Left + 16f, _engine.Map.Right - 16f);
                        Y = opp.Y + F(1);
                    }
                    return null;
                }
                case "justHit":
                {
                    string hid = S(0);
                    return string.IsNullOrEmpty(hid) ? (_justHitIds.Count > 0) : (_justHitIds.Contains(hid) || _hitEnemyOnce.Contains(hid));
                }
                case "getTargetState": return (int)(_engine.GetOpponent(this)?.ActionState ?? FighterActionState.Normal);
                case "getTargetSP":
                case "getCurrentTarget":
                    return _engine.GetOpponent(this);
                case "getSelf":
                case "getOwner":
                case "getOwnerTop":
                case "getMcCtrl":
                case "getEffectCtrl":
                    return this;
                case "getEnergy":
                    return Energy;
                case "getEnergyOverload":
                    return EnergyOverLoad;
                case "hasEnergy":
                    return Energy >= F(0) && (B(1, false) ? !EnergyOverLoad : true);
                case "addEnergy":
                    Energy = Math.Min(EnergyMax, Energy + Math.Max(0f, F(0)));
                    if (Energy >= EnergyMax) EnergyOverLoad = false;
                    return null;
                case "useEnergy":
                case "loseEnergy":
                    UseEnergy(F(0));
                    return null;
                case "setVisible":
                    Visible = B(0, true);
                    return null;
                case "getAction":
                    return DoingAction ?? FighterSpecialFrame.Idle;
                case "getTarget":
                    return _engine.GetOpponent(this);
                case "getFPS":
                    return BvnConfig.FpsGame;
                case "nextFrame":
                    if (ActiveMc != null && CurrentFrame < ActiveMc.FrameCount) CurrentFrame++;
                    return null;
                case "moveLEFT":
                    VecX = -Math.Abs(F(0, Speed));
                    return null;
                case "moveRIGHT":
                    VecX = Math.Abs(F(0, Speed));
                    return null;
                case "speedDown":
                    SpeedBuffMult = BvnConfig.ClampF(1f - F(0, 0.3f), 0.25f, 1f);
                    _spdBuffFrames = Math.Max(60, I(1, 3) * BvnConfig.FpsGame);
                    return null;
                case "skill2":
                    Action.Skill2 = S(0, FighterSpecialFrame.Skill2);
                    return null;
                case "dashSnd":
                    _engine.EmitAudio(new AudioEvent { PackKind = "Ui", ClipName = "snd_ghost_jump" });
                    return null;
                case "ghostStep":
                    _ghostStepIng = true;
                    _ghostStepTimer = Math.Max(8, I(0, 12));
                    return null;
                case "endGhostStep":
                    _ghostStepIng = false;
                    _ghostStepTimer = 0;
                    return null;
                case "loseQi":
                    Qi = Math.Max(0f, Qi - F(0));
                    return null;
                case "loseHp":
                    if (_engine.AllowLoseHp && IsAlive)
                    {
                        Hp = Math.Max(1f, Hp - Math.Max(0f, F(0)));
                    }
                    return null;
                case "loseHpPercent":
                    if (_engine.AllowLoseHp && IsAlive)
                    {
                        Hp = Math.Max(1f, Hp - HpMax * BvnConfig.ClampF(F(0), 0f, 1f));
                    }
                    return null;
                case "addHpPercent":
                    Hp = Math.Min(HpMax, Hp + HpMax * BvnConfig.ClampF(F(0), 0f, 1f));
                    return null;
                case "setTargetVelocity":
                {
                    var opp = _engine.GetOpponent(this);
                    if (opp != null) { opp.VecX = F(0) * Direct; opp.VecY = F(1); }
                    return null;
                }
                case "setTargetDamping":
                {
                    var opp = _engine.GetOpponent(this);
                    if (opp != null) { opp.DampX = F(0); opp.DampY = F(1); }
                    return null;
                }
                case "addFollowEffect":
                {
                    string efId = S(0);
                    if (!string.IsNullOrEmpty(efId))
                        _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = efId, EntityId = EntityId, X = X, Y = Y, Direct = Direct });
                    return null;
                }
                case "getHitCheckRect":
                case "getHitRange":
                {
                    var fd = GetCurrentFrameData();
                    string cname = S(0);
                    if (fd != null && !string.IsNullOrEmpty(cname) && fd.Checks.TryGetValue(cname, out var rc))
                    {
                        var wr = rc.Transform(X, Y, Direct);
                        return new Dictionary<string, object> { ["x"] = wr.X, ["y"] = wr.Y, ["width"] = wr.Width, ["height"] = wr.Height };
                    }
                    return null;
                }
                case "targetInRange":
                {
                    var opp = _engine.GetOpponent(this);
                    if (opp == null) return false;
                    float rx = F(0); float ry = F(1);
                    return Math.Abs(opp.X - X) <= rx && Math.Abs(opp.Y - Y) <= ry;
                }
                case "doWanKai":
                case "parent.gotoAndStop":
                {
                    // The parent timeline reserves frame 1 for setup. Explicit targets
                    // are absolute frame numbers, while a zero argument means next.
                    int frame = I(0);
                    if (frame == 0) frame = ActiveFormFrame + 1;
                    var next = Bundle.Variants.Find(v => v.StartFrame + 1 == frame);
                    if (next != null && Bundle.Mcs.ContainsKey(next.McId))
                    {
                        ApplyForm(next, isInitialVariant: true);
                        CurrentFrame = 1;
                        if (m == "doWanKai" && HasFrame(FighterSpecialFrame.SayIntro))
                        {
                            ActionState = FighterActionState.WanKaiIng;
                            GoFrame(FighterSpecialFrame.SayIntro, true);
                        }
                        else
                        {
                            Idle();
                        }
                        return null;
                    }
                    if (Bundle.FrameForms.TryGetValue(frame, out var frameForm) && Bundle.Mcs.ContainsKey(frameForm.McId))
                    {
                        ApplyForm(frameForm, isInitialVariant: false);
                        CurrentFrame = 1;
                        if (m == "doWanKai" && HasFrame(FighterSpecialFrame.SayIntro))
                        {
                            ActionState = FighterActionState.WanKaiIng;
                            GoFrame(FighterSpecialFrame.SayIntro, true);
                        }
                        else
                        {
                            Idle();
                        }
                        return null;
                    }
                    if (ActionState == FighterActionState.WanKaiIng)
                        AddQi(BvnConfig.QiMax);
                    else if (ActionState == FighterActionState.BishaIng)
                        AddQi(100);
                    // Fallback when a parent pose truly has no imported timeline.
                    Idle();
                    return null;
                }

                // $effect_ctrler
                case "walk": _engine.EmitAudio(new AudioEvent { PackKind = "Shared", ClipName = "step" + ((CurrentFrame % 3) + 1) }); return null;
                case "dash_sfx": _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "dash", X = X, Y = Y, Direct = Direct }); return null;
                case "jump": _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "jump", X = X, Y = Y, Direct = Direct }); return null;
                case "bisha":
                {
                    bool isSuper = B(0, false);
                    string faceKey = S(1);
                    string faceName = (Variant != null && !string.IsNullOrEmpty(faceKey) && Variant.BishaFaces.TryGetValue(faceKey, out var bf))
                        ? bf : (Variant != null && Variant.BishaFaces.TryGetValue("bs", out var df) ? df : "bsface1");
                    _engine.EmitVisual(new VisualEvent
                    {
                        Kind = VisualEventKind.BishaCutIn,
                        EntityId = EntityId,
                        FighterPack = PackId,
                        FaceName = faceName,
                        IsSuper = isSuper
                    });
                    return null;
                }
                case "endBisha": _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BishaEnd, EntityId = EntityId }); return null;
                case "startWanKai": _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BishaCutIn, EntityId = EntityId, FighterPack = PackId, IsSuper = true }); return null;
                case "endWanKai": _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BishaEnd, EntityId = EntityId }); return null;
                case "shadow":
                {
                    int rgb = args.Count >= 3 ? ((I(0) & 0xff) << 16) | ((I(1) & 0xff) << 8) | (I(2) & 0xff) : 0x4488ff;
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.ShadowStart, EntityId = EntityId, ColorRgb = rgb });
                    return null;
                }
                case "endShadow": _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.ShadowEnd, EntityId = EntityId }); return null;
                case "shake": _engine.TriggerCameraShake(F(0), F(1), 10); return null;
                case "startShake": _engine.TriggerCameraShake(F(0, 3f), F(1, 3f), 30); return null;
                case "endShake": _engine.TriggerCameraShake(0f, 0f, 0); return null;
                case "shine": _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Shine, ColorRgb = I(0, 0xffffff), Alpha = 0.28f }); return null;
                case "slowDown": _engine.TriggerSlowDown(F(0, 2f), I(1, 400)); return null;

                // Owner buff calls invoked via assist $assisterCtrler.getOwner()
                case "getCtrler":
                case "getBuffCtrl":
                    return this;
                case "attackUp":
                    AttackRate = 1f + F(0, 0.2f);
                    _atkBuffFrames = Math.Max(60, I(1, 5) * BvnConfig.FpsGame);
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "buff_effect_power", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BuffAuraStart, Id = "buff_power", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
                    return null;
                case "defenseUp":
                    DefenseRate = 1f + F(0, 0.2f);
                    _defBuffFrames = Math.Max(60, I(1, 5) * BvnConfig.FpsGame);
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "buff_effect_defense", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BuffAuraStart, Id = "buff_defense", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
                    return null;
                case "speedUp":
                    SpeedBuffMult = F(0, 1.5f);
                    _spdBuffFrames = Math.Max(60, I(1, 5) * BvnConfig.FpsGame);
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "buff_effect_speed", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BuffAuraStart, Id = "buff_speed", EntityId = EntityId, X = X, Y = Y, Direct = Direct });
                    return null;
                case "addHp":
                    Hp = Math.Min(HpMax, Hp + F(0));
                    return null;
            }
            return null;
        }
    }
}
