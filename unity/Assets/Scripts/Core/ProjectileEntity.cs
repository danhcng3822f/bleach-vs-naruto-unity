using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    /// <summary>
    /// Represents both fired bullets (Bullet.as) and spawned sub-attacker timelines (FighterAttacker.as).
    /// Executes its own extracted child SpriteTimelineData & AS3 timeline ASTs inside MatchEngine.
    /// </summary>
    public sealed class ProjectileEntity : ITimelineHost
    {
        public int EntityId;
        public string Name;
        public string PackKind; // "Fighter" or "Assist"
        public string PackId;
        public int SpriteCid;
        public int TeamId;
        public FighterEntity Owner;
        public bool IsBullet;

        public float X;
        public float Y;
        public int Direct = 1;
        public float VecX;
        public float VecY;
        public float DampX;
        public float DampY;
        public bool ApplyGravity;

        public bool Alive = true;
        public bool IsLooping = true;
        public bool Playing = true;
        public int CurrentFrame = 1; // 1-based
        public int Hp = 100;
        public bool HoldUntilOut = true;
        public bool Hitting = true;

        public HitVo HitTemplate;
        public SpriteTimelineData Timeline;

        private string _loopStartLabel;
        private string _hitLabel;
        private string _hitEndLabel;
        private string _hitTargetAction;
        private string _hitTargetChecker;
        private bool _followTargetX;
        private bool _followTargetY;
        private float _followOffsetX;
        private float _followOffsetY;
        private int _lifeTicks;
        private readonly HashSet<int> _hitEntities = new HashSet<int>();
        private readonly HashSet<int> _justHitEntities = new HashSet<int>();
        private readonly TimelineAstVm _vm = new TimelineAstVm();
        private readonly MatchEngine _engine;

        public ProjectileEntity(MatchEngine engine, int entityId, string name, FighterEntity owner, int teamId,
            SpriteTimelineData timeline, HitVo hitTemplate, bool isBullet)
        {
            _engine = engine;
            EntityId = entityId;
            Name = name;
            Owner = owner;
            TeamId = teamId;
            PackKind = owner != null ? "Fighter" : "Assist";
            PackId = owner != null ? owner.PackId : "";
            SpriteCid = timeline != null ? timeline.SpriteId : 0;
            Timeline = timeline;
            HitTemplate = hitTemplate?.Clone() ?? new HitVo { Id = name, Power = 40, HitType = HitType.Magic, HitX = 6, HurtTime = 400 };
            IsBullet = isBullet;
            IsLooping = isBullet;
            HitTemplate.OwnerEntityId = owner != null ? owner.EntityId : entityId;
            HitTemplate.OwnerTag = name;
        }

        public void ConfigureParams(Dictionary<string, object> p)
        {
            if (p == null) return;
            var opp = Owner != null ? _engine.GetOpponent(Owner) : null;
            if (p.TryGetValue("x", out var xv))
            {
                if (xv is Dictionary<string, object> xd)
                {
                    if (!IsBullet || xd.ContainsKey("moveToTarget") || xd.ContainsKey("followTarget") || xd.ContainsKey("offset"))
                    {
                        float offX = JsonMini.GetFloat(xd, "offset", 0f);
                        _followOffsetX = offX;
                        _followTargetX = JsonMini.ToBool(xd.TryGetValue("followTarget", out var ftv) ? ftv : null);
                        bool mvTarget = JsonMini.ToBool(xd.TryGetValue("moveToTarget", out var mtv) ? mtv : null);
                        if (mvTarget && opp != null)
                        {
                            float tx = opp.X + offX * Direct;
                            if (xd.TryGetValue("range", out var rxObj) && rxObj is List<object> rx && rx.Count >= 2 && Owner != null)
                            {
                                float minOff = JsonMini.ToFloat(rx[0]);
                                float maxOff = JsonMini.ToFloat(rx[1]);
                                float dist = Direct > 0 ? (tx - Owner.X) : (Owner.X - tx);
                                dist = BvnConfig.ClampF(dist, minOff, maxOff);
                                tx = Owner.X + dist * Direct;
                            }
                            X = tx;
                        }
                        else if (xd.ContainsKey("offset") && Owner != null)
                        {
                            X = Owner.X + offX * Direct;
                        }
                    }
                    else
                    {
                        float speedX = JsonMini.GetFloat(xd, "start", 10f);
                        VecX = speedX * Direct;
                    }
                }
                else
                {
                    VecX = JsonMini.ToFloat(xv) * Direct;
                }
            }
            else if (IsBullet)
            {
                VecX = 12f * Direct;
            }
            if (p.TryGetValue("y", out var yv))
            {
                if (yv is Dictionary<string, object> yd)
                {
                    if (!IsBullet || yd.ContainsKey("moveToTarget") || yd.ContainsKey("followTarget") || yd.ContainsKey("offset"))
                    {
                        float offY = JsonMini.GetFloat(yd, "offset", 0f);
                        _followOffsetY = offY;
                        _followTargetY = JsonMini.ToBool(yd.TryGetValue("followTarget", out var fyv) ? fyv : null);
                        bool mvTargetY = JsonMini.ToBool(yd.TryGetValue("moveToTarget", out var myv) ? myv : null);
                        if (mvTargetY && opp != null)
                        {
                            float ty = opp.Y + offY;
                            if (yd.TryGetValue("range", out var ryObj) && ryObj is List<object> ry && ry.Count >= 2 && Owner != null)
                            {
                                float distY = BvnConfig.ClampF(ty - Owner.Y, JsonMini.ToFloat(ry[0]), JsonMini.ToFloat(ry[1]));
                                ty = Owner.Y + distY;
                            }
                            Y = ty;
                        }
                        else if (yd.ContainsKey("offset") && Owner != null)
                        {
                            Y = Owner.Y + offY;
                        }
                    }
                    else
                    {
                        VecY = JsonMini.GetFloat(yd, "start", 0f);
                    }
                }
                else
                {
                    VecY = JsonMini.ToFloat(yv);
                }
            }
            if (p.TryGetValue("applyG", out var ag)) ApplyGravity = JsonMini.ToBool(ag);
            if (p.TryGetValue("hold", out var hd)) HoldUntilOut = JsonMini.ToBool(hd, true);
            if (p.TryGetValue("hp", out var hpv)) Hp = JsonMini.ToInt(hpv, 100);
            if (p.TryGetValue("loop", out var lv))
            {
                string ls = Convert.ToString(lv);
                if (!string.IsNullOrEmpty(ls))
                {
                    _loopStartLabel = ls;
                    IsLooping = true;
                }
            }
            if (p.TryGetValue("hit", out var hv)) _hitLabel = Convert.ToString(hv);
            if (p.TryGetValue("end", out var ev)) _hitEndLabel = Convert.ToString(ev);
        }

        public TimelineFrameData GetCurrentFrameData()
        {
            if (Timeline == null || Timeline.Frames.Count == 0) return null;
            int idx = BvnConfig.ClampI(CurrentFrame - 1, 0, Timeline.Frames.Count - 1);
            return Timeline.Frames[idx];
        }

        public void RenderPhysics()
        {
            if (!Alive) return;
            _lifeTicks++;
            int maxTicks = IsBullet ? 600 : 480;
            if (_lifeTicks > maxTicks)
            {
                Alive = false;
                return;
            }

            if ((_followTargetX || _followTargetY) && Owner != null)
            {
                var opp = _engine.GetOpponent(Owner);
                if (opp != null)
                {
                    if (_followTargetX) X = opp.X + _followOffsetX * Direct;
                    if (_followTargetY) Y = opp.Y + _followOffsetY;
                }
            }

            X += VecX * BvnConfig.SpeedPlusDefault;
            Y += VecY * BvnConfig.SpeedPlusDefault;

            if (DampX > 0f)
            {
                if (Math.Abs(VecX) <= DampX) VecX = 0f;
                else VecX -= Math.Sign(VecX) * DampX;
            }
            if (ApplyGravity)
            {
                VecY += BvnConfig.GravityAdd;
            }
            else if (DampY > 0f)
            {
                if (Math.Abs(VecY) <= DampY) VecY = 0f;
                else VecY -= Math.Sign(VecY) * DampY;
            }

            if (Timeline != null && CurrentFrame >= 1 && CurrentFrame <= Timeline.Frames.Count)
            {
                var fd = GetCurrentFrameData();
                if (!string.IsNullOrEmpty(_hitTargetAction) && !string.IsNullOrEmpty(_hitTargetChecker) && fd != null)
                {
                    if (fd.Checks.TryGetValue(_hitTargetChecker, out var chk))
                    {
                        var worldChk = chk.Transform(X, Y, Direct);
                        if (_engine.CheckAnyEnemyBodyOverlap(TeamId, worldChk))
                        {
                            string go = _hitTargetAction;
                            _hitTargetAction = null;
                            _hitTargetChecker = null;
                            GotoAndPlay(go);
                        }
                    }
                }
            }

            if (IsBullet && (_engine.IsOutOfBounds(X, Y) || (ApplyGravity && Y >= _engine.StageBottom)))
            {
                if (!string.IsNullOrEmpty(_hitEndLabel))
                {
                    string lbl = _hitEndLabel;
                    _hitEndLabel = null;
                    VecX = 0; VecY = 0;
                    IsLooping = false;
                    GotoAndPlay(lbl);
                }
                else if (Y >= _engine.StageBottom || _engine.IsOutOfBounds(X, Y))
                {
                    Alive = false;
                }
            }
        }

        public void RenderAnimate()
        {
            if (!Alive || Timeline == null || Timeline.Frames.Count == 0) return;

            ExecuteFrameScript(CurrentFrame);
            if (!Alive || !Playing) return;

            var fd = GetCurrentFrameData();
            if (fd != null)
            {
                if (fd.Labels.Contains("remove"))
                {
                    Alive = false;
                    return;
                }
                if (fd.Labels.Contains("hit_over"))
                {
                    Hitting = false;
                    IsLooping = false;
                }
            }

            if (CurrentFrame < Timeline.FrameCount)
            {
                CurrentFrame++;
            }
            else if (IsLooping)
            {
                int target = !string.IsNullOrEmpty(_loopStartLabel) ? Timeline.GetLabelFrame(_loopStartLabel) : 1;
                CurrentFrame = target >= 1 ? target : 1;
            }
            else
            {
                Alive = false;
            }
        }

        private void ExecuteFrameScript(int frame)
        {
            if (Timeline == null) return;
            var fd = GetCurrentFrameData();
            if (fd != null && fd.Sounds.Count > 0)
            {
                foreach (int sid in fd.Sounds)
                    _engine.EmitSwfSound(PackKind, PackId, sid);
            }
            if (Timeline.FrameScripts.TryGetValue(frame, out var stmts))
                _vm.Execute(stmts, this);
        }

        public void CollectActiveHits(List<HitVo> dest)
        {
            if (!Alive || !Hitting) return;
            var fd = GetCurrentFrameData();
            if (fd == null || fd.Hits.Count == 0) return;

            foreach (var kv in fd.Hits)
            {
                var r = kv.Value.Transform(X, Y, Direct);
                if (r.IsEmpty) continue;
                var h = (Owner?.HitModel?.GetHitVoByDisplayName(kv.Key) ?? HitTemplate).Clone();
                h.OwnerEntityId = EntityId;
                h.OwnerTag = kv.Key;
                h.OwnerDirect = Direct;
                h.PowerRate *= (Owner != null ? Owner.AttackRate : 1f);
                if (Owner != null && (Owner.Action.IsBisha || Owner.Action.IsBishaSuper))
                    h.IsBisha = true;
                h.CurrentRect = r;
                dest.Add(h);
            }
        }

        public void OnClashDepleted()
        {
            Hitting = false;
            IsLooping = false;
            if (!string.IsNullOrEmpty(_hitLabel))
            {
                string lbl = _hitLabel;
                _hitLabel = null;
                VecX = 0; VecY = 0;
                GotoAndPlay(lbl);
            }
            else
            {
                Alive = false;
            }
        }

        public void NotifyHitTarget(int targetEntityId)
        {
            _hitEntities.Add(targetEntityId);
            _justHitEntities.Add(targetEntityId);
            if (IsBullet && !HoldUntilOut)
            {
                Hitting = false;
                IsLooping = false;
                if (!string.IsNullOrEmpty(_hitLabel))
                {
                    string lbl = _hitLabel;
                    _hitLabel = null;
                    VecX = 0; VecY = 0;
                    GotoAndPlay(lbl);
                }
                else
                {
                    Alive = false;
                }
            }
        }

        public bool HasAlreadyHit(int targetId) => HoldUntilOut ? false : _hitEntities.Contains(targetId);

        // ITimelineHost implementation
        public void Stop()
        {
            Playing = false;
            IsLooping = false;
            if (!IsBullet && Timeline != null && CurrentFrame >= Timeline.FrameCount)
                Alive = false;
        }
        public void Play() { Playing = true; }

        public void GotoAndPlay(string frameOrLabel)
        {
            if (Timeline == null) return;
            Playing = true;
            if (int.TryParse(frameOrLabel, out int f))
                CurrentFrame = BvnConfig.ClampI(f, 1, Math.Max(1, Timeline.FrameCount));
            else
            {
                int lf = Timeline.GetLabelFrame(frameOrLabel);
                if (lf >= 1) CurrentFrame = lf;
            }
        }

        public void GotoAndStop(string frameOrLabel)
        {
            GotoAndPlay(frameOrLabel);
            Playing = false;
        }

        public object ResolveMember(string name)
        {
            if (name == "$attacker_ctrler" || name == "owner_fighter_ctrler" || name == "parent") return this;
            if (name == "owner_mc_ctrler" || name == "owner") return Owner;
            return null;
        }

        public object CallMethod(string m, List<object> args)
        {
            switch (m)
            {
                case "move":
                {
                    float mx = args.Count > 0 ? JsonMini.ToFloat(args[0]) : 0f;
                    float my = args.Count > 1 ? JsonMini.ToFloat(args[1]) : 0f;
                    VecX = mx * Direct;
                    VecY = my;
                    return null;
                }
                case "damping":
                    DampX = args.Count > 0 ? JsonMini.ToFloat(args[0]) : 0f;
                    DampY = args.Count > 1 ? JsonMini.ToFloat(args[1]) : 0f;
                    return null;
                case "stop": Stop(); return null;
                case "endAct": Hitting = false; IsLooping = false; return null;
                case "removeSelf":
                case "onRemove":
                    Alive = false;
                    return null;
                case "gotoAndPlay": if (args.Count > 0) GotoAndPlay(Convert.ToString(args[0])); return null;
                case "gotoAndStop": if (args.Count > 0) GotoAndStop(Convert.ToString(args[0])); return null;
                case "setHitTarget":
                    _hitTargetChecker = args.Count > 0 ? Convert.ToString(args[0]) : null;
                    _hitTargetAction = args.Count > 1 ? Convert.ToString(args[1]) : null;
                    return null;
                case "setTouchFloor":
                    _hitLabel = args.Count > 0 ? Convert.ToString(args[0]) : _hitLabel;
                    return null;
                case "setCrossMap":
                    return null;
                case "stopFollowTarget":
                    _followTargetX = false;
                    _followTargetY = false;
                    return null;
                case "moveToTarget":
                {
                    var opp = Owner != null ? _engine.GetOpponent(Owner) : null;
                    if (opp != null)
                    {
                        if (args.Count > 0 && args[0] != null) X = opp.X + JsonMini.ToFloat(args[0]) * Direct;
                        if (args.Count > 1 && args[1] != null) Y = opp.Y + JsonMini.ToFloat(args[1]);
                    }
                    return null;
                }
                case "justHit": return _justHitEntities.Count > 0;
                case "getTargetState": return Owner != null ? (int)(_engine.GetOpponent(Owner)?.ActionState ?? FighterActionState.Normal) : 0;
                case "getTargetSP":
                case "getCurrentTarget":
                    return Owner != null ? _engine.GetOpponent(Owner) : null;
                case "getOwner":
                case "getOwnerTop":
                    return Owner;
                case "fire":
                case "addAttacker":
                {
                    if (args.Count > 0 && Owner != null)
                        _engine.SpawnChild(Owner, Name, this.X, this.Y, Direct, Convert.ToString(args[0]),
                            args.Count > 1 ? args[1] as Dictionary<string, object> : null, m == "fire");
                    return null;
                }
            }
            return null;
        }
    }
}
