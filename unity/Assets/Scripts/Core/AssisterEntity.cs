using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    /// <summary>
    /// Port of Assister.as + AssisterCtrler.as driving support character timeline, hits, and owner buffs.
    /// </summary>
    public sealed class AssisterEntity : ITimelineHost
    {
        public int EntityId;
        public string PackId;
        public int TeamId;
        public FighterEntity Owner;
        public AssistBundleData Bundle;

        public float X;
        public float Y;
        public int Direct = 1;
        public float VecX;
        public float VecY;
        public float DampX;
        public float DampY;

        public bool Alive = true;
        public bool Playing = true;
        public int CurrentFrame = 1;
        public bool IsFinished;
        public bool IsApplyG;

        private string _hitTargetChecker;
        private string _hitTargetAction;
        private string _touchFloorFrame;
        private bool _wasInAir;
        private bool _justHit;
        private int _lifeTicks;
        private readonly HitModel _hitModel;
        private readonly TimelineAstVm _vm = new TimelineAstVm();
        private readonly MatchEngine _engine;

        public AssisterEntity(MatchEngine engine, int entityId, FighterEntity owner, AssistBundleData bundle)
        {
            _engine = engine;
            EntityId = entityId;
            Owner = owner;
            TeamId = owner.TeamId;
            PackId = bundle.Pack;
            Bundle = bundle;
            _hitModel = new HitModel(bundle.Actions);

            Direct = owner.Direct;
            X = owner.X - Direct * 60f;
            Y = owner.Y;
            // Assister.goFight() in Flash jumps straight to frame 2 so frame-1 stop() calls don't freeze playback
            CurrentFrame = (bundle?.Main != null && bundle.Main.FrameCount >= 2) ? 2 : 1;
        }

        public TimelineFrameData GetCurrentFrameData()
        {
            var tl = Bundle?.Main;
            if (tl == null || tl.Frames.Count == 0) return null;
            int idx = BvnConfig.ClampI(CurrentFrame - 1, 0, tl.Frames.Count - 1);
            return tl.Frames[idx];
        }

        public void RenderPhysics()
        {
            if (!Alive) return;
            if (++_lifeTicks > 480)
            {
                Alive = false;
                return;
            }
            X += VecX * BvnConfig.SpeedPlusDefault;
            Y += VecY * BvnConfig.SpeedPlusDefault;
            if (DampX > 0f) VecX = Math.Abs(VecX) <= DampX ? 0f : VecX - Math.Sign(VecX) * DampX;
            if (IsApplyG)
            {
                VecY = Math.Min(BvnConfig.Gravity, VecY + BvnConfig.GravityAdd);
                if (Y < _engine.StageBottom)
                {
                    _wasInAir = true;
                }
                else
                {
                    Y = _engine.StageBottom;
                    VecY = 0f;
                    if (_wasInAir && !string.IsNullOrEmpty(_touchFloorFrame))
                    {
                        string lbl = _touchFloorFrame;
                        _touchFloorFrame = null;
                        GotoAndPlay(lbl);
                    }
                    _wasInAir = false;
                }
            }
            else if (DampY > 0f)
            {
                VecY = Math.Abs(VecY) <= DampY ? 0f : VecY - Math.Sign(VecY) * DampY;
            }

            if (!string.IsNullOrEmpty(_hitTargetAction) && !string.IsNullOrEmpty(_hitTargetChecker))
            {
                var fd = GetCurrentFrameData();
                if (fd != null && fd.Checks.TryGetValue(_hitTargetChecker, out var chk))
                {
                    if (_engine.CheckAnyEnemyBodyOverlap(TeamId, chk.Transform(X, Y, Direct)))
                    {
                        string lbl = _hitTargetAction;
                        _hitTargetAction = null;
                        _hitTargetChecker = null;
                        GotoAndPlay(lbl);
                    }
                }
            }
        }

        public void RenderAnimate()
        {
            if (!Alive || Bundle?.Main == null || Bundle.Main.Frames.Count == 0)
            {
                Alive = false;
                return;
            }
            var tl = Bundle.Main;
            var fd = GetCurrentFrameData();
            if (fd != null)
            {
                foreach (int sid in fd.Sounds)
                    _engine.EmitSwfSound("Assist", PackId, sid);
            }
            if (tl.FrameScripts.TryGetValue(CurrentFrame, out var stmts))
                _vm.Execute(stmts, this);

            if (!Alive) return;
            if (Playing)
            {
                if (CurrentFrame < tl.FrameCount) CurrentFrame++;
                else Alive = false;
            }
        }

        public void CollectActiveHits(List<HitVo> dest)
        {
            if (!Alive || IsFinished) return;
            var fd = GetCurrentFrameData();
            if (fd == null || fd.Hits.Count == 0) return;

            foreach (var kv in fd.Hits)
            {
                var r = kv.Value.Transform(X, Y, Direct);
                if (r.IsEmpty) continue;
                var vo = (_hitModel.GetHitVoByDisplayName(kv.Key) ?? new HitVo
                {
                    Id = kv.Key, Power = 45, HitType = HitType.DaHeavy, HitX = 6, HurtTime = 600
                }).Clone();
                vo.OwnerEntityId = EntityId;
                vo.OwnerDirect = Direct;
                vo.OwnerTag = kv.Key;
                vo.CurrentRect = r;
                dest.Add(vo);
            }
        }

        public void NotifyHit() => _justHit = true;

        // ITimelineHost
        public void Stop()
        {
            Playing = false;
            if (Bundle?.Main != null && CurrentFrame >= Bundle.Main.FrameCount)
                Alive = false;
        }
        public void Play() { Playing = true; }

        public void GotoAndPlay(string frameOrLabel)
        {
            var tl = Bundle?.Main;
            if (tl == null) return;
            Playing = true;
            if (int.TryParse(frameOrLabel, out int f))
                CurrentFrame = BvnConfig.ClampI(f, 1, Math.Max(1, tl.FrameCount));
            else
            {
                int lf = tl.GetLabelFrame(frameOrLabel);
                if (lf >= 1) CurrentFrame = lf;
            }
        }

        public void GotoAndStop(string frameOrLabel) { GotoAndPlay(frameOrLabel); Playing = false; }

        public object ResolveMember(string name)
        {
            if (name == "$assisterCtrler" || name == "this" || name == "effect" || name == "owner_ctrler" || name == "owner_buff")
                return name == "$assisterCtrler" || name == "this" ? (object)this : name;
            return null;
        }

        public object CallMethod(string m, List<object> args)
        {
            switch (m)
            {
                case "defineActions": return null;
                case "move":
                    VecX = (args.Count > 0 ? JsonMini.ToFloat(args[0]) : 0f) * Direct;
                    VecY = args.Count > 1 ? JsonMini.ToFloat(args[1]) : 0f;
                    return null;
                case "damping":
                    DampX = args.Count > 0 ? JsonMini.ToFloat(args[0]) : 0f;
                    DampY = args.Count > 1 ? JsonMini.ToFloat(args[1]) : 0f;
                    return null;
                case "stop": Stop(); return null;
                case "endAct": IsFinished = true; return null;
                case "finish":
                case "removeSelf": Alive = false; return null;
                case "setApplyG": IsApplyG = args.Count > 0 && JsonMini.ToBool(args[0]); return null;
                case "setTouchFloor": _touchFloorFrame = args.Count > 0 ? Convert.ToString(args[0]) : null; return null;
                case "setDirectToTarget":
                {
                    var opp = Owner != null ? _engine.GetOpponent(Owner) : null;
                    if (opp != null) Direct = X < opp.X ? 1 : -1;
                    return null;
                }
                case "moveToTarget":
                {
                    var opp = Owner != null ? _engine.GetOpponent(Owner) : null;
                    if (opp != null)
                    {
                        if (args.Count > 0 && args[0] != null) X = opp.X + JsonMini.ToFloat(args[0]) * Direct;
                        if (args.Count > 1 && args[1] != null) Y = opp.Y + JsonMini.ToFloat(args[1]);
                        if (args.Count < 3 || JsonMini.ToBool(args[2], true)) Direct = X < opp.X ? 1 : -1;
                    }
                    return null;
                }
                case "checkHitOwner":
                {
                    if (Owner != null && args.Count > 0)
                    {
                        var fd = GetCurrentFrameData();
                        string chkName = Convert.ToString(args[0]);
                        if (fd != null && fd.Checks.TryGetValue(chkName, out var chk))
                            return chk.Transform(X, Y, Direct).Overlaps(Owner.GetBodyRect());
                    }
                    return false;
                }
                case "gotoAndPlay": if (args.Count > 0) GotoAndPlay(Convert.ToString(args[0])); return null;
                case "gotoAndStop": if (args.Count > 0) GotoAndStop(Convert.ToString(args[0])); return null;
                case "setHitTarget":
                    _hitTargetChecker = args.Count > 0 ? Convert.ToString(args[0]) : null;
                    _hitTargetAction = args.Count > 1 ? Convert.ToString(args[1]) : null;
                    return null;
                case "justHit": return _justHit;
                case "getOwner":
                case "getOwnerTop":
                    return Owner;
                case "getTargetState": return Owner != null ? (int)(_engine.GetOpponent(Owner)?.ActionState ?? FighterActionState.Normal) : 0;
                case "getTargetSP":
                case "getCurrentTarget":
                    return Owner != null ? _engine.GetOpponent(Owner) : null;
                case "addAttacker":
                case "fire":
                {
                    if (args.Count > 0)
                    {
                        string childName = Convert.ToString(args[0]);
                        var p = args.Count > 1 ? args[1] as Dictionary<string, object> : null;
                        _engine.SpawnAssistChild(this, childName, p);
                    }
                    return null;
                }
                // Effect helper calls bridged via $assisterCtrler.effect.*
                case "bisha":
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BishaCutIn, EntityId = EntityId, FighterPack = PackId });
                    return null;
                case "endBisha":
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.BishaEnd, EntityId = EntityId });
                    return null;
                case "shadow":
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.ShadowStart, EntityId = EntityId, ColorRgb = args.Count >= 3 ? ((JsonMini.ToInt(args[0]) & 0xff) << 16) | ((JsonMini.ToInt(args[1]) & 0xff) << 8) | (JsonMini.ToInt(args[2]) & 0xff) : 0x5588ff });
                    return null;
                case "endShadow":
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.ShadowEnd, EntityId = EntityId });
                    return null;
                case "shine":
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Shine, ColorRgb = args.Count > 0 ? JsonMini.ToInt(args[0], 0xffffff) : 0xffffff, Alpha = 0.25f });
                    return null;
                case "dash":
                    _engine.EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "dash", X = X, Y = Y, Direct = Direct });
                    return null;
                case "walk":
                    _engine.EmitAudio(new AudioEvent { PackKind = "Shared", ClipName = "step1" });
                    return null;
            }
            return null;
        }
    }
}
