using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    public enum MatchPhase
    {
        Intro = 0,
        Fighting = 1,
        RoundEnd = 2,
        MatchEnd = 3
    }

    public sealed class MatchSetup
    {
        public GameMode Mode = GameMode.SingleVsCpu;
        public MapBundleData Map;
        public List<(FighterBundleData Bundle, string VariantId, CatalogVariantEntry Assist)> P1Team = new List<(FighterBundleData, string, CatalogVariantEntry)>();
        public List<(FighterBundleData Bundle, string VariantId, CatalogVariantEntry Assist)> P2Team = new List<(FighterBundleData, string, CatalogVariantEntry)>();
        public Dictionary<string, AssistBundleData> LoadedAssists = new Dictionary<string, AssistBundleData>(StringComparer.Ordinal);
        public SaveProfile Settings = new SaveProfile();
        public int ArcadeStageIndex;
        public float EnemyAttackRate = 1f;
        public float EnemyHpRate = 1f;
        public MusouMissionData MusouMission;
        public List<FighterBundleData> MusouWaveFighters = new List<FighterBundleData>();
    }

    /// <summary>
    /// Fixed 60Hz deterministic simulation step (plus 30Hz timeline animate sub-step) driving
    /// fighters, assists, bullets, collisions, hitstop, round progression, training tools, and Musou waves.
    /// </summary>
    public sealed class MatchEngine
    {
        public MatchSetup Setup { get; }
        public MapBundleData Map { get; }
        public float StageBottom => Map?.PlayerBottom ?? 540f;
        public bool AllowLoseHp { get; private set; } = true;
        public MatchPhase Phase { get; private set; } = MatchPhase.Intro;

        public FighterEntity P1;
        public FighterEntity P2;
        public List<FighterEntity> ExtraEnemies = new List<FighterEntity>(); // Musou wave mobs
        public List<ProjectileEntity> Projectiles = new List<ProjectileEntity>();
        public List<AssisterEntity> Assisters = new List<AssisterEntity>();
        public CameraController2D Camera = new CameraController2D();

        public int P1Wins;
        public int P2Wins;
        public List<int> P1WinComicTypes = new List<int>();
        public List<int> P2WinComicTypes = new List<int>();
        public int P1TeamCursor;
        public int P2TeamCursor;
        public int CurrentRound = 1;
        public int TimeRemainingSec;
        public string BannerMessage;
        public string BannerCode;
        public int WinnerTeam; // 0 = none/draw, 1 = P1, 2 = P2
        public bool IsSameFighter { get; private set; }
        public bool IsSameAssister { get; private set; }

        // Training specifics
        public TrainingDummyMode TrainingMode = TrainingDummyMode.Stand;
        public bool ShowHitboxesOverlay;
        public List<string> InputHistory = new List<string>();

        // Output event queues drained every frame by StageRenderer & AudioController
        public List<VisualEvent> VisualEvents = new List<VisualEvent>();
        public List<AudioEvent> AudioEvents = new List<AudioEvent>();

        private int _nextEntityId = 1;
        private int _tickCount;
        private int _animationTick;
        // One hit per target per continuous active hitbox, including during hitstop.
        private readonly HashSet<(int owner, string slot)> _activeBoxes = new HashSet<(int, string)>();
        private readonly HashSet<(int owner, string slot, int target)> _connected = new HashSet<(int, string, int)>();
        private int _phaseTimer;
        private int _timeTick;
        private int _freezeFrames;
        private int _slowRate = 1;
        private int _slowFrames;
        private int _blackBackPauseFrames;
        private int _blackBackCasterId;
        private string _blackBackFollowEffectId;
        private float _blackBackX;
        private float _blackBackY;
        private int _blackBackDirect = 1;
        private int _musouWave;
        private int _waveBannerTicks;
        private int _roundWinner;
        private string _lastTrainingInput;
        public int MusouWave => _musouWave;
        private float _p1LastRoundHp;
        private float _p2LastRoundHp;

        private readonly List<HitVo> _scratchHitsA = new List<HitVo>(16);
        private readonly List<HitVo> _scratchHitsB = new List<HitVo>(16);
        private readonly List<HitVo> _clashHitsA = new List<HitVo>(16);
        private readonly List<HitVo> _clashHitsB = new List<HitVo>(16);

        public bool IsBlackBackPaused => _blackBackPauseFrames > 0;

        public MatchEngine(MatchSetup setup)
        {
            Setup = setup;
            Map = setup.Map ?? new MapBundleData { Id = "pubu", P1X = 350, P1Y = 500, P2X = 630, P2Y = 500, Bottom = 600, PlayerBottom = 540, Left = 0, Right = 960 };
            Camera.SetStageBounds(Map);
            int roundTime = (setup.Mode == GameMode.MusouArcade && setup.MusouMission != null && setup.MusouMission.TimeSec > 0)
                ? setup.MusouMission.TimeSec
                : setup.Settings.RoundTimeSec;
            TimeRemainingSec = setup.Mode == GameMode.Training ? -1 : roundTime;

            SpawnCurrentFighters(fullReset: true);
            BeginIntro();
        }

        private void SpawnCurrentFighters(bool fullReset)
        {
            ClearRoundState();
            float hpMax = BvnConfig.DefaultHpMax * Setup.Settings.HpRate;
            if (Setup.P1Team.Count > 0)
            {
                var t1 = Setup.P1Team[BvnConfig.ClampI(P1TeamCursor, 0, Setup.P1Team.Count - 1)];
                P1 = new FighterEntity(this, _nextEntityId++, 1, t1.Bundle, t1.VariantId, hpMax)
                {
                    ClassicMode = Setup.Settings.ClassicMode,
                    IsCpu = GameModeUtil.IsWatch(Setup.Mode),
                    AssistCatalog = t1.Assist
                };
                if (P1.IsCpu) P1.Ai = new FighterAiController(P1, Setup.Settings.AiLevel);
                if (!fullReset && GameModeUtil.IsTeamMode(Setup.Mode) && _p1LastRoundHp > 0)
                    P1.Hp = P1.HpRedTrail = Math.Min(P1.HpMax, _p1LastRoundHp);
                P1.ResetForRound(Map.P1X, Map.P1Y, 1, fullReset);
            }

            if (Setup.Mode == GameMode.MusouArcade)
            {
                SpawnMusouWave(1);
                return;
            }

            if (Setup.P2Team.Count > 0)
            {
                float enemyHpMult = Setup.EnemyHpRate > 0f ? Setup.EnemyHpRate : 1f;
                float enemyAtkRate = Setup.EnemyAttackRate > 0f ? Setup.EnemyAttackRate : 1f;
                var t2 = Setup.P2Team[BvnConfig.ClampI(P2TeamCursor, 0, Setup.P2Team.Count - 1)];
                P2 = new FighterEntity(this, _nextEntityId++, 2, t2.Bundle, t2.VariantId, hpMax * enemyHpMult)
                {
                    ClassicMode = Setup.Settings.ClassicMode,
                    AttackRate = enemyAtkRate,
                    IsCpu = GameModeUtil.IsVsCpu(Setup.Mode) || GameModeUtil.IsWatch(Setup.Mode) || Setup.Mode == GameMode.Training,
                    AssistCatalog = t2.Assist
                };
                if (P2.IsCpu)
                {
                    P2.Ai = new FighterAiController(P2, Setup.Settings.AiLevel);
                    if (Setup.Mode == GameMode.Training) P2.Ai.TrainingMode = TrainingMode;
                }
                if (!fullReset && GameModeUtil.IsTeamMode(Setup.Mode) && _p2LastRoundHp > 0)
                    P2.Hp = P2.HpRedTrail = Math.Min(P2.HpMax, _p2LastRoundHp);
                P2.ResetForRound(Map.P2X, Map.P2Y, -1, fullReset);
            }

            IsSameFighter = P1 != null && P2 != null &&
                            string.Equals(P1.Bundle.Pack, P2.Bundle.Pack, StringComparison.OrdinalIgnoreCase);
            IsSameAssister = P1?.AssistCatalog != null && P2?.AssistCatalog != null &&
                             string.Equals(P1.AssistCatalog.Id, P2.AssistCatalog.Id, StringComparison.OrdinalIgnoreCase);
            Camera.FocusTwo(P1, P2);
            Camera.Update(true);
        }

        private void SpawnMusouWave(int wave)
        {
            _musouWave = wave;
            Projectiles.Clear();
            Assisters.Clear();
            ExtraEnemies.Clear();
            var pool = Setup.MusouWaveFighters.Count > 0 ? Setup.MusouWaveFighters :
                new List<FighterBundleData> { Setup.P2Team.Count > 0 ? Setup.P2Team[0].Bundle : P1.Bundle };

            int spawned = 0;
            if (Setup.MusouMission != null && Setup.MusouMission.Waves.Count > 0)
            {
                int wIdx = BvnConfig.ClampI(wave - 1, 0, Setup.MusouMission.Waves.Count - 1);
                var wData = Setup.MusouMission.Waves[wIdx];
                float atkScale = 1f + Math.Max(0, Setup.MusouMission.EnemyLevel - 1) * 0.1f;
                foreach (var sp in wData.Enemies)
                {
                    FighterBundleData matched = null;
                    if (!string.IsNullOrEmpty(sp.Id))
                    {
                        foreach (var pb in pool)
                            if (string.Equals(pb.Pack, sp.Id, StringComparison.OrdinalIgnoreCase)) { matched = pb; break; }
                    }
                    float hpMax = sp.Hp > 0f ? sp.Hp : (sp.IsBoss ? 650f : 320f) * Math.Max(1, Setup.MusouMission.EnemyLevel);
                    for (int k = 0; k < Math.Max(1, sp.Amount); k++)
                    {
                        var bd = matched ?? pool[spawned % pool.Count];
                        string vid = bd.Variants.Count > 0 ? bd.Variants[0].Id : bd.Pack;
                        var mob = new FighterEntity(this, _nextEntityId++, 2, bd, vid, hpMax)
                        {
                            IsCpu = true,
                            AttackRate = atkScale
                        };
                        mob.Ai = new FighterAiController(mob, BvnConfig.ClampI(Setup.MusouMission.EnemyLevel + (sp.IsBoss ? 2 : 0), 1, 6), 500 + spawned * 31);
                        mob.ResetForRound(BvnConfig.ClampF(Map.P2X + (spawned - 1) * 70f, Map.Left + 40f, Map.Right - 40f), Map.P2Y, -1, true);
                        if (spawned == 0) P2 = mob;
                        else ExtraEnemies.Add(mob);
                        spawned++;
                    }
                }
            }

            if (spawned == 0)
            {
                int count = Math.Min(5, 1 + wave);
                float hpMax = 350f + wave * 120f;
                for (int i = 0; i < count; i++)
                {
                    var bd = pool[i % pool.Count];
                    string vid = bd.Variants.Count > 0 ? bd.Variants[0].Id : bd.Pack;
                    var mob = new FighterEntity(this, _nextEntityId++, 2, bd, vid, hpMax)
                    {
                        IsCpu = true
                    };
                    mob.Ai = new FighterAiController(mob, BvnConfig.ClampI(1 + wave, 1, 5), 500 + i * 31);
                    mob.ResetForRound(BvnConfig.ClampF(Map.P2X + (i - 1) * 70f, Map.Left + 40f, Map.Right - 40f), Map.P2Y, -1, true);
                    if (i == 0) P2 = mob;
                    else ExtraEnemies.Add(mob);
                }
            }
            IsSameFighter = P1 != null && P2 != null &&
                            string.Equals(P1.Bundle.Pack, P2.Bundle.Pack, StringComparison.OrdinalIgnoreCase);
            IsSameAssister = P1?.AssistCatalog != null && P2?.AssistCatalog != null &&
                             string.Equals(P1.AssistCatalog.Id, P2.AssistCatalog.Id, StringComparison.OrdinalIgnoreCase);
            Camera.FocusTwo(P1, P2);
            Camera.Update(true);
        }

        public void StartBlackBackPause(int casterEntityId, int frames, string followEffectId, float x, float y, int direct)
        {
            _blackBackCasterId = casterEntityId;
            _blackBackPauseFrames = Math.Max(_blackBackPauseFrames, frames);
            _blackBackFollowEffectId = followEffectId;
            _blackBackX = x;
            _blackBackY = y;
            _blackBackDirect = direct;
            EmitVisual(new VisualEvent
            {
                Kind = VisualEventKind.BlackBackPause,
                EntityId = casterEntityId,
                DurationMs = (int)Math.Round(frames * 1000f / BvnConfig.FpsGame)
            });
        }

        private void BeginIntro()
        {
            if (Setup.Mode == GameMode.Training)
            {
                Phase = MatchPhase.Fighting;
                AllowLoseHp = true;
                BannerMessage = null;
                BannerCode = null;
                return;
            }
            Phase = MatchPhase.Intro;
            AllowLoseHp = false;
            if (CurrentRound == 1)
            {
                _phaseTimer = 210;
                BannerMessage = null;
                BannerCode = null;
                if (P1 != null)
                {
                    P1.SayIntro();
                    Camera.FocusOne(P1);
                }
            }
            else
            {
                _phaseTimer = 110;
                bool isFinal = !GameModeUtil.IsTeamMode(Setup.Mode) && P1Wins == 1 && P2Wins == 1;
                BannerMessage = isFinal ? "FINAL ROUND" : $"ROUND {CurrentRound}";
                BannerCode = isFinal ? "final" : $"round_{BvnConfig.ClampI(CurrentRound, 1, 5)}";
            }
        }

        public void SkipIntro()
        {
            if (Phase != MatchPhase.Intro) return;
            _phaseTimer = 1;
            Camera.FocusTwo(P1, P2);
        }

        public void StepSimulation(InputSnapshot p1Input, InputSnapshot p2Input)
        {
            if (Phase == MatchPhase.MatchEnd) return;
            _tickCount++;

            if (_blackBackPauseFrames > 0)
            {
                _blackBackPauseFrames--;
                if (_blackBackPauseFrames == 0)
                {
                    EmitVisual(new VisualEvent { Kind = VisualEventKind.BlackBackResume, EntityId = _blackBackCasterId });
                    if (!string.IsNullOrEmpty(_blackBackFollowEffectId))
                    {
                        EmitVisual(new VisualEvent
                        {
                            Kind = VisualEventKind.Effect,
                            Id = _blackBackFollowEffectId,
                            EntityId = _blackBackCasterId,
                            X = _blackBackX,
                            Y = _blackBackY,
                            Direct = _blackBackDirect
                        });
                        _blackBackFollowEffectId = null;
                    }
                }
                Camera.Update();
                return;
            }

            if (_freezeFrames > 0)
            {
                _freezeFrames--;
                Camera.Update();
                return;
            }

            if (_slowFrames > 0)
            {
                _slowFrames--;
                if (_tickCount % Math.Max(2, _slowRate) != 0)
                {
                    Camera.Update();
                    return;
                }
            }

            if (_waveBannerTicks > 0 && --_waveBannerTicks == 0) BannerMessage = null;

            // Intro / RoundEnd / MatchEnd progression
            if (Phase == MatchPhase.Intro)
            {
                if (CurrentRound == 1)
                {
                    if (_phaseTimer == 150 && P2 != null)
                    {
                        P2.SayIntro();
                        Camera.FocusOne(P2);
                    }
                    else if (_phaseTimer == 90)
                    {
                        Camera.FocusTwo(P1, P2);
                        BannerMessage = "ROUND 1";
                        BannerCode = "round_1";
                    }
                    else if (_phaseTimer == 60)
                    {
                        BannerMessage = "READY!";
                        BannerCode = "ready";
                    }
                    else if (_phaseTimer == 30)
                    {
                        BannerMessage = "FIGHT!";
                        BannerCode = "fight";
                    }
                }
                else
                {
                    if (_phaseTimer == 60)
                    {
                        BannerMessage = "READY!";
                        BannerCode = "ready";
                    }
                    else if (_phaseTimer == 30)
                    {
                        BannerMessage = "FIGHT!";
                        BannerCode = "fight";
                    }
                }
                if (--_phaseTimer <= 0)
                {
                    Phase = MatchPhase.Fighting;
                    AllowLoseHp = true;
                    BannerMessage = null;
                    BannerCode = null;
                    Camera.FocusTwo(P1, P2);
                    P1?.Idle();
                    P2?.Idle();
                }
            }
            else if (Phase == MatchPhase.RoundEnd)
            {
                if (--_phaseTimer <= 0)
                {
                    AdvanceNextRoundOrFinish();
                    return;
                }
            }

            bool controlsEnabled = Phase == MatchPhase.Fighting;

            if (P1 != null)
            {
                InputSnapshot p1Act = P1.IsCpu && P1.Ai != null ? P1.Ai.Decide(P2) : p1Input;
                P1.RenderLogic(p1Act, controlsEnabled);
                if (Setup.Mode == GameMode.Training && controlsEnabled) RecordTrainingInput(P1.Input);
            }
            if (P2 != null)
            {
                InputSnapshot p2Act = P2.IsCpu && P2.Ai != null ? P2.Ai.Decide(P1) : p2Input;
                P2.RenderLogic(p2Act, controlsEnabled);
            }
            foreach (var mob in ExtraEnemies)
            {
                InputSnapshot mobIn = mob.Ai != null ? mob.Ai.Decide(P1) : default;
                mob.RenderLogic(mobIn, controlsEnabled);
            }

            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                Projectiles[i].RenderPhysics();
                if (!Projectiles[i].Alive) Projectiles.RemoveAt(i);
            }
            for (int i = Assisters.Count - 1; i >= 0; i--)
            {
                Assisters[i].RenderPhysics();
                if (!Assisters[i].Alive) Assisters.RemoveAt(i);
            }

            // Combat hits & clashes on 60Hz tick
            if (controlsEnabled)
                ResolveCombatHits();

            // 30Hz timeline animate sub-step (60Hz / 2)
            if (++_animationTick % 2 == 0)
            {
                P1?.RenderAnimateTick();
                P2?.RenderAnimateTick();
                foreach (var mob in ExtraEnemies) mob.RenderAnimateTick();
                for (int i = Projectiles.Count - 1; i >= 0; i--)
                {
                    Projectiles[i].RenderAnimate();
                    if (!Projectiles[i].Alive) Projectiles.RemoveAt(i);
                }
                for (int i = Assisters.Count - 1; i >= 0; i--)
                {
                    Assisters[i].RenderAnimate();
                    if (!Assisters[i].Alive) Assisters.RemoveAt(i);
                }
            }

            // Round countdown & training auto-regen
            if (Phase == MatchPhase.Fighting)
            {
                if (Setup.Mode == GameMode.Training)
                {
                    if (P1 != null && !P1.Action.IsHurting)
                        P1.Hp = Math.Min(P1.HpMax, P1.Hp + 3f);
                    if (P2 != null && !P2.Action.IsHurting)
                        P2.Hp = Math.Min(P2.HpMax, P2.Hp + 3f);
                    if (P1 != null) P1.Qi = BvnConfig.QiMax;
                    if (P1 != null) P1.FzQi = BvnConfig.FzQiMax;
                }
                else if (TimeRemainingSec > 0 && ++_timeTick >= BvnConfig.FpsGame)
                {
                    _timeTick = 0;
                    TimeRemainingSec--;
                    if (TimeRemainingSec == 0) OnTimeOver();
                }
            }

            Camera.Update();
        }

        private void ResolveCombatHits()
        {
            // Resolve mid-air projectile vs projectile clashes before applying hits to fighters
            ResolveProjectileClashes();

            // Collect BOTH teams' active hits before applying damage so simultaneous strikes trade cleanly
            _scratchHitsA.Clear();
            _scratchHitsB.Clear();

            P1?.CollectActiveHits(_scratchHitsA);
            P2?.CollectActiveHits(_scratchHitsB);
            foreach (var mob in ExtraEnemies) mob.CollectActiveHits(_scratchHitsB);

            foreach (var proj in Projectiles)
            {
                if (!proj.Alive || !proj.Hitting) continue;
                if (proj.TeamId == 1) proj.CollectActiveHits(_scratchHitsA);
                else proj.CollectActiveHits(_scratchHitsB);
            }
            foreach (var ast in Assisters)
            {
                if (ast.TeamId == 1) ast.CollectActiveHits(_scratchHitsA);
                else ast.CollectActiveHits(_scratchHitsB);
            }

            _activeBoxes.Clear();
            foreach (var h in _scratchHitsA) _activeBoxes.Add((h.OwnerEntityId, h.OwnerTag ?? h.Id));
            foreach (var h in _scratchHitsB) _activeBoxes.Add((h.OwnerEntityId, h.OwnerTag ?? h.Id));
            if (_connected.Count > 0) _connected.RemoveWhere(hit => !_activeBoxes.Contains((hit.owner, hit.slot)));

            // Apply P1 hits to P2 / ExtraEnemies
            ApplyHitsToTarget(_scratchHitsA, P2);
            foreach (var mob in ExtraEnemies) ApplyHitsToTarget(_scratchHitsA, mob);

            // Apply P2 hits to P1
            ApplyHitsToTarget(_scratchHitsB, P1);

            if (Setup.Mode == GameMode.MusouArcade && Phase == MatchPhase.Fighting && !P2.IsAlive)
                AdvanceMusouEnemies();

            // Soft pushbox separation when neither fighter is crossing/airborne
            if (P1 != null && P2 != null && P1.IsAlive && P2.IsAlive && !P1.IsCross && !P2.IsCross)
            {
                var r1 = P1.GetBodyRect();
                var r2 = P2.GetBodyRect();
                if (r1.Overlaps(r2) && Math.Abs(P1.Y - P2.Y) < 40f)
                {
                    float push = 2.5f;
                    if (P1.X <= P2.X) { P1.X -= push; P2.X += push; }
                    else { P1.X += push; P2.X -= push; }
                }
            }
        }

        private void ResolveProjectileClashes()
        {
            for (int i = 0; i < Projectiles.Count; i++)
            {
                var p1 = Projectiles[i];
                if (!p1.Alive || !p1.Hitting || !p1.IsBullet || p1.TeamId != 1) continue;
                _clashHitsA.Clear();
                p1.CollectActiveHits(_clashHitsA);
                if (_clashHitsA.Count == 0) continue;

                for (int j = 0; j < Projectiles.Count && p1.Alive && p1.Hitting; j++)
                {
                    var p2 = Projectiles[j];
                    if (!p2.Alive || !p2.Hitting || !p2.IsBullet || p2.TeamId == 1) continue;
                    _clashHitsB.Clear();
                    p2.CollectActiveHits(_clashHitsB);
                    if (_clashHitsB.Count == 0) continue;

                    bool collided = false;
                    FloatRect clashRect = default;
                    int d1 = 0, d2 = 0;
                    foreach (var h1 in _clashHitsA)
                    {
                        foreach (var h2 in _clashHitsB)
                        {
                            var inter = h1.CurrentRect.Intersection(h2.CurrentRect);
                            if (!inter.IsEmpty)
                            {
                                collided = true;
                                clashRect = inter;
                                d1 = Math.Max(1, h1.GetDamage());
                                d2 = Math.Max(1, h2.GetDamage());
                                break;
                            }
                        }
                        if (collided) break;
                    }
                    if (!collided) continue;

                    p1.Hp -= d2;
                    p2.Hp -= d1;
                    EmitVisual(new VisualEvent
                    {
                        Kind = VisualEventKind.Effect,
                        Id = "hit_4",
                        X = clashRect.CenterX,
                        Y = clashRect.CenterY,
                        Direct = 1
                    });
                    if (p1.Hp <= 0) p1.OnClashDepleted();
                    if (p2.Hp <= 0) p2.OnClashDepleted();
                }
            }
        }

        private void ApplyHitsToTarget(List<HitVo> hits, FighterEntity target)
        {
            if (target == null || !target.CanReceiveHit || hits.Count == 0) return;
            var body = target.GetBodyRect();
            foreach (var h in hits)
            {
                var inter = h.CurrentRect.Intersection(body);
                if (inter.IsEmpty || !_connected.Add((h.OwnerEntityId, h.OwnerTag ?? h.Id, target.EntityId))) continue;

                // Notify owner entity to unlock combo cancels/justHit & trigger hitstop
                var ownerFighter = FindFighter(h.OwnerEntityId);
                if (ownerFighter != null)
                {
                    ownerFighter.NotifyHitConnected(h);
                }
                else
                {
                    ProjectileEntity ownerProj = null;
                    foreach (var proj in Projectiles)
                        if (proj.EntityId == h.OwnerEntityId) { ownerProj = proj; break; }
                    if (ownerProj != null)
                    {
                        if (!ownerProj.Alive || !ownerProj.Hitting || ownerProj.HasAlreadyHit(target.EntityId)) continue;
                        ownerProj.NotifyHitTarget(target.EntityId);
                        ownerProj.Owner?.AddQi(h.Power * (ownerProj.IsBullet ? BvnConfig.QiAddHitBulletRate : BvnConfig.QiAddHitAttackerRate));
                    }
                    else
                    {
                        foreach (var ast in Assisters)
                        {
                            if (ast.EntityId != h.OwnerEntityId) continue;
                            ast.NotifyHit();
                            ast.Owner?.AddQi(h.Power * BvnConfig.QiAddHitAssisterRate);
                            break;
                        }
                    }
                }

                target.BeHit(h, inter);
                _freezeFrames = Math.Max(_freezeFrames, h.IsHeavy() ? 5 : 2);
                break;
            }
        }

        public bool CheckAnyEnemyBodyOverlap(int attackerTeamId, FloatRect worldRect)
        {
            if (worldRect.IsEmpty) return false;
            if (attackerTeamId == 1)
            {
                if (P2 != null && P2.IsAlive && P2.GetBodyRect().Overlaps(worldRect)) return true;
                foreach (var mob in ExtraEnemies)
                    if (mob.IsAlive && mob.GetBodyRect().Overlaps(worldRect)) return true;
            }
            else
            {
                if (P1 != null && P1.IsAlive && P1.GetBodyRect().Overlaps(worldRect)) return true;
            }
            return false;
        }

        public FighterEntity GetOpponent(FighterEntity self)
        {
            if (self == null) return null;
            if (self.TeamId == 1) return P2;
            return P1;
        }

        private FighterEntity FindFighter(int entityId)
        {
            if (P1?.EntityId == entityId) return P1;
            if (P2?.EntityId == entityId) return P2;
            foreach (var mob in ExtraEnemies) if (mob.EntityId == entityId) return mob;
            return null;
        }

        public float GetEntityX(int entityId)
        {
            var fighter = FindFighter(entityId);
            if (fighter != null) return fighter.X;
            foreach (var p in Projectiles) if (p.EntityId == entityId) return p.X;
            foreach (var a in Assisters) if (a.EntityId == entityId) return a.X;
            return 0f;
        }

        public object FindAttackerHost(int teamId, string name)
        {
            foreach (var p in Projectiles)
                if (p.TeamId == teamId && p.Name == name && p.Alive) return p;
            return null;
        }

        public void SpawnChild(FighterEntity owner, string _sourceContext, float baseX, float baseY, int direct,
            string mcName, Dictionary<string, object> p, bool isBullet)
        {
            if (owner == null || string.IsNullOrEmpty(mcName)) return;
            var cur = owner.GetCurrentFrameData();
            int cid = 0;
            float spawnX = baseX + 20f * direct;
            float spawnY = baseY - 35f;

            if (cur != null && cur.Spawns.TryGetValue(mcName, out var spInfo))
            {
                cid = spInfo.Cid;
                spawnX = owner.X + spInfo.X * direct;
                spawnY = owner.Y + spInfo.Y;
            }
            else if (owner.ActiveMc != null && owner.ActiveMc.DiscoveredChildren.TryGetValue(mcName, out int foundCid))
            {
                cid = foundCid;
            }

            SpriteTimelineData childTl = null;
            if (cid > 0) owner.Bundle.Children.TryGetValue(cid, out childTl);
            var hitVo = owner.HitModel?.GetHitVoByDisplayName(mcName);
            var proj = new ProjectileEntity(this, _nextEntityId++, mcName, owner, owner.TeamId, childTl, hitVo, isBullet)
            {
                X = spawnX,
                Y = spawnY,
                Direct = direct
            };
            proj.ConfigureParams(p);
            Projectiles.Add(proj);
        }

        public void SpawnAssistChild(AssisterEntity assist, string mcName, Dictionary<string, object> p)
        {
            if (assist == null || string.IsNullOrEmpty(mcName)) return;
            int cid = 0;
            float spawnX = assist.X;
            float spawnY = assist.Y;
            var cur = assist.GetCurrentFrameData();
            if (cur != null && cur.Spawns.TryGetValue(mcName, out var spInfo))
            {
                cid = spInfo.Cid;
                spawnX = assist.X + spInfo.X * assist.Direct;
                spawnY = assist.Y + spInfo.Y;
            }
            else if (assist.Bundle.Main != null && assist.Bundle.Main.DiscoveredChildren.TryGetValue(mcName, out int fcid))
            {
                cid = fcid;
            }
            SpriteTimelineData tl = null;
            if (cid > 0) assist.Bundle.Children.TryGetValue(cid, out tl);
            var proj = new ProjectileEntity(this, _nextEntityId++, mcName, assist.Owner, assist.TeamId, tl, null, false)
            {
                PackKind = "Assist",
                PackId = assist.PackId,
                X = spawnX,
                Y = spawnY,
                Direct = assist.Direct
            };
            proj.ConfigureParams(p);
            Projectiles.Add(proj);
        }

        public bool TryCallAssist(FighterEntity caller)
        {
            if (caller?.AssistCatalog == null) return false;
            if (!Setup.LoadedAssists.TryGetValue(caller.AssistCatalog.Pack, out var assistBundle)) return false;
            var ast = new AssisterEntity(this, _nextEntityId++, caller, assistBundle);
            Assisters.Add(ast);
            string fxId = (caller.Variant != null && caller.Variant.ComicType == 1) ? "fz_naruto" : "fz_bleach";
            EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = fxId, X = ast.X, Y = ast.Y, Direct = ast.Direct });
            return true;
        }

        public bool IsOutOfBounds(float x, float y) =>
            x < Map.Left - 240f || x > Map.Right + 240f || y < -300f || y > Map.Bottom + 240f;

        // Called after all targets have received this tick's hits. Mutating the wave
        // inside BeHit would invalidate the ExtraEnemies iterator and skip trades.
        private void AdvanceMusouEnemies()
        {
            int next = ExtraEnemies.FindIndex(mob => mob.IsAlive);
            if (next >= 0)
            {
                P2 = ExtraEnemies[next];
                ExtraEnemies.RemoveAt(next);
                Camera.FocusTwo(P1, P2);
                return;
            }
            int maxWave = Setup.MusouMission?.Waves.Count > 0 ? Setup.MusouMission.Waves.Count : 5;
            if (_musouWave < maxWave)
            {
                BannerMessage = $"WAVE {_musouWave} CLEAR!";
                _waveBannerTicks = BvnConfig.FpsGame;
                SpawnMusouWave(_musouWave + 1);
                return;
            }
            Phase = MatchPhase.RoundEnd;
            _roundWinner = 1;
            _phaseTimer = BvnConfig.FpsGame;
            _waveBannerTicks = 0;
            AllowLoseHp = false;
            BannerMessage = "MUSOU CLEAR!";
            EmitVisual(new VisualEvent { Kind = VisualEventKind.Effect, Id = "kobg", X = P2.X, Y = P2.Y, Direct = P2.Direct });
            EmitAudio(new AudioEvent { PackKind = "Ui", ClipName = "snd_ko" });
            P1.DoWin();
        }

        public void OnFighterDied(FighterEntity dead)
        {
            if (Setup.Mode == GameMode.Training)
            {
                dead.Hp = dead.HpMax;
                dead.IsAlive = true;
                dead.Idle();
                return;
            }
            if (Setup.Mode == GameMode.MusouArcade && dead.TeamId == 2) return;
            if (Phase != MatchPhase.Fighting) return;
            _waveBannerTicks = 0;
            _roundWinner = dead.TeamId == 2 ? 1 : 2;
            AllowLoseHp = false;
            Phase = MatchPhase.RoundEnd;
            _phaseTimer = 150;
            bool bishaKo = dead.WasKilledByBisha;
            EmitVisual(new VisualEvent
            {
                Kind = VisualEventKind.Effect,
                Id = "kobg",
                X = dead.X,
                Y = dead.Y,
                Direct = dead.Direct,
                IsSuper = bishaKo
            });
            EmitAudio(new AudioEvent { PackKind = "Ui", ClipName = bishaKo ? "snd_ko_bs" : "snd_ko" });
            TriggerSlowDown(2.5f, 1200);
            if (dead.TeamId == 2)
            {
                P1Wins++;
                P1WinComicTypes.Add(P1?.Variant?.ComicType ?? 0);
                BannerMessage = "K.O.! P1 WINS";
                BannerCode = "ko";
                P1?.DoWin();
            }
            else
            {
                P2Wins++;
                P2WinComicTypes.Add(P2?.Variant?.ComicType ?? 0);
                BannerMessage = "K.O.! P2 WINS";
                BannerCode = "ko";
                P2?.DoWin();
            }
        }

        private void OnTimeOver()
        {
            AllowLoseHp = false;
            Phase = MatchPhase.RoundEnd;
            _phaseTimer = 140;
            _waveBannerTicks = 0;
            if (Setup.Mode == GameMode.MusouArcade)
            {
                _roundWinner = 2;
                BannerMessage = "TIME OVER";
                return;
            }
            float p1Pct = P1 != null ? P1.Hp / P1.HpMax : 0f;
            float p2Pct = P2 != null ? P2.Hp / P2.HpMax : 0f;
            if (Math.Abs(p1Pct - p2Pct) < 0.001f)
            {
                BannerMessage = "TIME OVER - DRAW!";
                BannerCode = "draw";
            }
            else if (p1Pct > p2Pct)
            {
                P1Wins++;
                P1WinComicTypes.Add(P1?.Variant?.ComicType ?? 0);
                _roundWinner = 1;
                BannerMessage = "TIME OVER - P1 WINS";
                BannerCode = "timeover";
                P1?.DoWin();
            }
            else
            {
                P2Wins++;
                P2WinComicTypes.Add(P2?.Variant?.ComicType ?? 0);
                _roundWinner = 2;
                BannerMessage = "TIME OVER - P2 WINS";
                BannerCode = "timeover";
                P2?.DoWin();
            }
        }

        private void AdvanceNextRoundOrFinish()
        {
            if (Setup.Mode == GameMode.MusouArcade)
            {
                WinnerTeam = _roundWinner;
                Phase = MatchPhase.MatchEnd;
                return;
            }
            if (GameModeUtil.IsTeamMode(Setup.Mode))
            {
                if (_roundWinner == 2) P1TeamCursor++;
                if (_roundWinner == 1) P2TeamCursor++;
                float timeRate = Setup.Settings.RoundTimeSec <= 0
                    ? 1f
                    : BvnConfig.ClampF((float)TimeRemainingSec / Setup.Settings.RoundTimeSec, 0f, 1f);
                float p1Heal = P1 != null ? Math.Max(P1.HpMax * 0.05f, P1.HpMax * 0.2f * timeRate) : 0f;
                float p2Heal = P2 != null ? Math.Max(P2.HpMax * 0.05f, P2.HpMax * 0.2f * timeRate) : 0f;
                _p1LastRoundHp = _roundWinner == 1 ? Math.Min(P1.HpMax, P1.Hp + p1Heal) : 0f;
                _p2LastRoundHp = _roundWinner == 2 ? Math.Min(P2.HpMax, P2.Hp + p2Heal) : 0f;

                if (P1TeamCursor >= Setup.P1Team.Count)
                {
                    Phase = MatchPhase.MatchEnd; WinnerTeam = 2; BannerMessage = "P2 VICTORY!"; BannerCode = "winner"; return;
                }
                if (P2TeamCursor >= Setup.P2Team.Count)
                {
                    Phase = MatchPhase.MatchEnd; WinnerTeam = 1; BannerMessage = "P1 VICTORY!"; BannerCode = "winner"; return;
                }
                CurrentRound++;
                TimeRemainingSec = Setup.Settings.RoundTimeSec;
                SpawnCurrentFighters(fullReset: false);
                BeginIntro();
                return;
            }

            if (P1Wins >= 2 || P2Wins >= 2)
            {
                Phase = MatchPhase.MatchEnd;
                WinnerTeam = P1Wins >= 2 ? 1 : 2;
                BannerMessage = WinnerTeam == 1 ? "P1 VICTORY!" : "P2 VICTORY!";
                BannerCode = "winner";
                return;
            }
            CurrentRound++;
            TimeRemainingSec = Setup.Settings.RoundTimeSec;
            SpawnCurrentFighters(fullReset: true);
            BeginIntro();
        }

        private void ClearRoundState()
        {
            _timeTick = _animationTick = _roundWinner = _waveBannerTicks = 0;
            _blackBackPauseFrames = _freezeFrames = _slowFrames = 0;
            _blackBackFollowEffectId = null;
            _connected.Clear();
            _activeBoxes.Clear();
            Projectiles.Clear();
            Assisters.Clear();
            AudioEvents.Clear();
            VisualEvents.Clear();
            Camera.ClearShake();
        }

        public void ResetTrainingPositions()
        {
            if (Setup.Mode != GameMode.Training) return;
            InputHistory.Clear();
            _lastTrainingInput = null;
            SpawnCurrentFighters(fullReset: true);
        }

        public void CycleTrainingDummyMode()
        {
            TrainingMode = (TrainingDummyMode)(((int)TrainingMode + 1) % 4);
            if (P2?.Ai != null) P2.Ai.TrainingMode = TrainingMode;
        }

        private void RecordTrainingInput(in InputSnapshot inp)
        {
            string entry = "";
            if (inp.Up) entry += "W";
            if (inp.Down) entry += "S";
            if (inp.Left) entry += "A";
            if (inp.Right) entry += "D";
            if (inp.AttackJustDownFrames == 2) entry += "J";
            if (inp.Jump && !inp.PrevJump) entry += "K";
            if (inp.DashJustDownFrames == 2) entry += "L";
            if (inp.SkillJustDownFrames == 2) entry += "U";
            if (inp.SuperJustDownFrames == 2) entry += "I";
            if (inp.Special && !inp.PrevSpecial) entry += "O";
            if (inp.Wankai && !inp.PrevWankai) entry += "P";
            if (entry == _lastTrainingInput) return;
            _lastTrainingInput = entry;
            if (entry.Length > 0)
            {
                InputHistory.Add(entry);
                if (InputHistory.Count > 12) InputHistory.RemoveAt(0);
            }
        }

        public void EmitVisual(VisualEvent ev) => VisualEvents.Add(ev);
        public void EmitAudio(AudioEvent ev) => AudioEvents.Add(ev);

        public void EmitSwfSound(string packKind, string packId, int soundCid)
        {
            AudioEvents.Add(new AudioEvent
            {
                PackKind = packKind,
                PackId = packId,
                ClipName = "snd_" + soundCid
            });
        }

        public void TriggerCameraShake(float x, float y, int frames) => Camera.Shake(x, y, frames);

        public void TriggerSlowDown(float rate, int durationMs)
        {
            _slowRate = Math.Max(2, (int)Math.Round(rate));
            _slowFrames = Math.Max(1, (durationMs * BvnConfig.FpsGame) / 1000);
        }
    }
}
