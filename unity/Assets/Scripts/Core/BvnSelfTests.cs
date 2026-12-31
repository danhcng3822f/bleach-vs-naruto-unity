using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    /// <summary>Deterministic pure-C# self-tests callable inside Unity Editor menu checks or CI.</summary>
    public static class BvnSelfTests
    {
        public static List<string> RunAll()
        {
            var failures = new List<string>();
            TestJsonRoundtrip(failures);
            TestTimelineVm(failures);
            TestPhysicsAndMatch(failures);
            TestHurtBreakExplodeAndReplace(failures);
            TestGhostStepAndJump(failures);
            TestFloorBounceTanAndLie(failures);
            TestSimultaneousHitAndProjectileClash(failures);
            TestMissionAndMusouParsing(failures);
            TestAiHurtBreakInput(failures);
            TestCameraAspectAndEntityLifecycles(failures);
            TestInputAndAnimation(failures);
            TestGuardAndMeters(failures);
            TestHitWindowsAndWaves(failures);
            TestTeamAndCampaign(failures);
            TestParityEnhancements(failures);
            return failures;
        }

        private static void Assert(bool cond, string msg, List<string> failures)
        {
            if (!cond) failures.Add(msg);
        }

        private static FighterBundleData MakeTestBundle(int comicType, bool withIdleHitbox = false)
        {
            var idleFrame = new TimelineFrameData
            {
                FrameNumber = 1,
                Labels = { FighterSpecialFrame.Idle },
                Bdmn = new FloatRect(-15, -60, 30, 60)
            };
            if (withIdleHitbox)
                idleFrame.Hits["k1atm"] = new FloatRect(-5, -55, 65, 45);

            var bundle = new FighterBundleData
            {
                Pack = comicType == 1 ? "naruto_test" : "ichigo_test",
                Variants =
                {
                    new FighterVariantData
                    {
                        Id = "v1", McId = 1, ComicType = comicType, Speed = 8f, JumpPower = 15f,
                        Hits = { ["k1"] = new HitVo { Id = "k1", Power = 50, HitX = 5, HurtTime = 400 } }
                    }
                },
                Mcs =
                {
                    [1] = new SpriteTimelineData
                    {
                        SpriteId = 1,
                        FrameCount = 5,
                        Frames =
                        {
                            idleFrame,
                            new TimelineFrameData { FrameNumber = 2, Labels = { FighterSpecialFrame.Hurt }, Bdmn = new FloatRect(-15, -60, 30, 60) },
                            new TimelineFrameData { FrameNumber = 3, Labels = { FighterSpecialFrame.HurtFly }, Bdmn = new FloatRect(-15, -60, 30, 60) },
                            new TimelineFrameData { FrameNumber = 4, Labels = { FighterSpecialFrame.HurtFlyTan }, Bdmn = new FloatRect(-15, -60, 30, 60) },
                            new TimelineFrameData { FrameNumber = 5, Labels = { FighterSpecialFrame.HurtFlyLie }, Bdmn = new FloatRect(-15, -60, 30, 60) }
                        }
                    }
                }
            };
            var timeline = bundle.Mcs[1];
            foreach (var frame in timeline.Frames)
                foreach (var label in frame.Labels) timeline.LabelToFrame[label] = frame.FrameNumber;
            return bundle;
        }

        private static MatchSetup Duel(GameMode mode, FighterBundleData fighter)
        {
            return new MatchSetup
            {
                Mode = mode,
                Map = new MapBundleData { P1X = 300, P2X = 336, P1Y = 540, P2Y = 540, PlayerBottom = 540 },
                P1Team = { (fighter, "v1", null) },
                P2Team = { (MakeTestBundle(1), "v1", null) }
            };
        }

        private static void Tick(MatchEngine engine, int count)
        {
            for (int i = 0; i < count; i++) engine.StepSimulation(default, default);
        }

        private static void TestInputAndAnimation(List<string> failures)
        {
            var bundle = MakeTestBundle(0);
            var timeline = bundle.Mcs[1];
            timeline.LabelToFrame[FighterSpecialFrame.Walk] = 2;
            timeline.Frames[1].Labels.Add(FighterSpecialFrame.Walk);
            var engine = new MatchEngine(Duel(GameMode.Training, bundle));
            Tick(engine, 90);
            Assert(engine.P1.CurrentFrame == 1, "Idle advanced into a different move", failures);
            var tap = new InputSnapshot { Jump = true }.WithPendingButtons(default);
            engine.StepSimulation(tap, default);
            Tick(engine, 6);
            Assert(engine.P1.Action.JumpTimes == 1 && engine.P1.IsInAir, "One tap consumed the air jump", failures);
            engine.StepSimulation(tap, default);
            Assert(engine.P1.Action.JumpTimes == 0 && engine.P1.VecY < 0, "Second tap did not trigger air jump", failures);
            Assert(engine.InputHistory.Count == 2 && engine.InputHistory[1] == "K", "Repeated training taps missing", failures);
            Tick(engine, 140);
            Assert(!engine.P1.IsInAir && engine.P1.Action.JumpTimes == 2, "Landing did not restore both jumps", failures);
            engine.StartBlackBackPause(1, 20, null, 0, 0, 1);
            engine.ResetTrainingPositions();
            Assert(!engine.IsBlackBackPaused && engine.InputHistory.Count == 0, "Training reset kept stale input or freeze", failures);

            bundle.Variants[0].StartFrame = 1;
            bundle.Variants.Add(new FighterVariantData { Id = "v2", McId = 1, StartFrame = 2 });
            bundle.Variants.Add(new FighterVariantData { Id = "v3", McId = 1, StartFrame = 3 });
            engine.P1.CallMethod("doWanKai", new List<object>());
            Assert(engine.P1.VariantId == "v2", "Implicit transformation did not choose the next form", failures);
            engine.P1.CallMethod("doWanKai", new List<object> { 4 });
            Assert(engine.P1.VariantId == "v3", "Explicit transformation used a relative frame", failures);
            engine.P1.CallMethod("parent.gotoAndStop", new List<object> { 5 });
            Assert(engine.P1.Playing && engine.P1.ActionState == FighterActionState.Normal, "Unavailable parent pose froze the fighter", failures);
        }

        private static void TestGuardAndMeters(List<string> failures)
        {
            var engine = new MatchEngine(Duel(GameMode.SingleVsPeople, MakeTestBundle(0)));
            engine.SkipIntro();
            Tick(engine, 2);
            var f = engine.P1;
            f.UseEnergy(30);
            f.FzQi = 0;
            Tick(engine, 48);
            Assert(f.Energy == 70 && Math.Abs(f.FzQi - 4.8f) < 0.001f, "Energy cooldown or assist recharge ran at the wrong speed", failures);
            Tick(engine, 2);
            Assert(f.Energy == 72, "Energy did not resume after the cooldown", failures);
            var hit = new HitVo { Id = "k1", Power = 100, OwnerEntityId = engine.P2.EntityId, OwnerDirect = -1, HurtTime = 400 };
            for (int i = 0; i < 9; i++) engine.StepSimulation(new InputSnapshot { Down = true }, default);
            f.BeHit(hit, default);
            Assert(f.Hp == f.HpMax - 5 && Math.Abs(f.Energy - 55.2f) < 0.001f && f.Qi == 8 && !f.CanReceiveHit,
                "Guard must reduce damage, use energy and grant a short hit gap", failures);
            for (int i = 0; i < 4; i++) f.RenderAnimateTick();
            Assert(f.CanReceiveHit, "Guard hit gap did not expire", failures);
            f.NotifyHitConnected(new HitVo { Id = "strong", Power = 200 });
            f.NotifyHitConnected(new HitVo { Id = "ultimate", Power = 200, IsBisha = true });
            Assert(f.Qi == 23, "Strong hits must cap at 15 Qi and Bisha must not charge itself", failures);
            f.Energy = 1;
            f.BeHit(hit, default);
            Assert(f.Hp == f.HpMax - 20 && f.Energy == 0 && f.Action.IsHurting, "Exhausted guard should break", failures);
            for (int i = 0; i < 4; i++) f.RenderAnimateTick();
            Assert(f.CanReceiveHit && f.Action.IsHurting, "Guard break left the fighter invulnerable throughout stun", failures);
        }

        private static void TestHitWindowsAndWaves(List<string> failures)
        {
            var fighter = MakeTestBundle(0, true);
            var duel = new MatchEngine(Duel(GameMode.SingleVsPeople, fighter));
            duel.SkipIntro();
            Tick(duel, 5);
            Assert(duel.P2.Hp == duel.P2.HpMax - 50, "Held hit region applied more than once", failures);
            Assert(Math.Abs(duel.P1.Qi - 8.5f) < 0.001f && Math.Abs(duel.P2.Qi - 4f) < 0.001f, "Hit Qi must follow the incoming power", failures);
            var boxes = fighter.Mcs[1].Frames[0].Hits;
            var region = boxes["k1atm"];
            boxes.Clear();
            Tick(duel, 8);
            boxes["k1atm"] = region;
            Tick(duel, 1);
            Assert(duel.P2.Hp == duel.P2.HpMax - 100, "New hit region could not hit again", failures);

            var setup = Duel(GameMode.MusouArcade, fighter);
            setup.MusouMission = new MusouMissionData();
            for (int i = 0; i < 2; i++)
                setup.MusouMission.Waves.Add(new MusouWaveData { Enemies = { new MusouEnemySpawn { Amount = 2, Hp = 20 } } });
            var wave = new MatchEngine(setup);
            wave.SkipIntro();
            wave.P2.X = wave.ExtraEnemies[0].X = 336;
            Tick(wave, 1);
            Assert(wave.MusouWave == 2 && wave.P2.IsAlive && wave.ExtraEnemies.Count == 1,
                "One attack must finish both targets before the next wave spawns", failures);
            var survivor = wave.ExtraEnemies[0];
            wave.P2.LoseHp(1000);
            wave.P1.CurrentFrame = 2;
            Tick(wave, 3);
            Assert(wave.P2 == survivor && wave.GetOpponent(wave.P1) == survivor, "A defeated target remained selected", failures);
            survivor.LoseHp(1000);
            Tick(wave, 90);
            Assert(wave.Phase == MatchPhase.MatchEnd && wave.WinnerTeam == 1, "Final wave did not finish the mission", failures);

            var loss = new MatchEngine(setup);
            loss.SkipIntro();
            Tick(loss, 1);
            loss.P1.LoseHp(10000);
            Tick(loss, 300);
            Assert(loss.Phase == MatchPhase.MatchEnd && loss.WinnerTeam == 2, "Musou loss started a second duel round", failures);
        }

        private static void TestTeamAndCampaign(List<string> failures)
        {
            var fighter = MakeTestBundle(0);
            var setup = Duel(GameMode.TeamVsPeople, fighter);
            setup.Settings.RoundTimeSec = 1;
            setup.P2Team.Add((fighter, "v1", null));
            setup.P1Team.Add((fighter, "v1", null));
            var team = new MatchEngine(setup);
            team.SkipIntro();
            team.P1.Hp = 450;
            team.P2.Hp = 150;
            Tick(team, 201);
            Assert(team.P2TeamCursor == 1 && team.P1.Hp == 500, "Timeout did not rotate the loser and apply Flash 5%-20% time-based heal", failures);
            team.SkipIntro();
            Tick(team, 1);
            team.P1.LoseHp(1000);
            Tick(team, 240);
            Assert(team.P1TeamCursor == 1 && team.P1.Hp == team.P1.HpMax, "Replacement inherited a teammate's HP", failures);

            var cat = new CatalogData();
            for (int i = 0; i < 6; i++) cat.Fighters.Add(new CatalogVariantEntry { Id = "f" + i, Pack = "p" + i, Extracted = true });
            cat.Assists.Add(new CatalogVariantEntry { Id = "a", Pack = "a", Extracted = true });
            cat.Maps.Add(new CatalogMapEntry { Id = "m", Pack = "m", Extracted = true });
            var flow = new GameFlowController(cat, new SaveProfile());
            flow.StartModeSelection(GameMode.TeamVsCpu);
            flow.TrySelectFighter(cat.Fighters[4]);
            flow.EnsureSelectionsFilled();
            Assert(flow.P1FighterPicks[0] == cat.Fighters[4] && flow.P1FighterPicks.Count == 3 && flow.P2FighterPicks.Count == 3,
                "Auto-pick erased a manual pick or left an incomplete team", failures);
            flow.StartModeSelection(GameMode.SingleArcade);
            flow.EnterBattle();
            var opponent = flow.P2FighterPicks[0];
            flow.OnMatchFinished(1);
            flow.EnterBattle();
            Assert(flow.ArcadeStageIndex == 0 && flow.P2FighterPicks[0] == opponent, "Rematch changed stage", failures);
            flow.OnMatchFinished(1);
            Assert(flow.ArcadeScore == 1000, "Replaying a stage awarded duplicate score", failures);
            for (int i = 1; i < flow.TotalArcadeStages && flow.AdvanceStage(); i++)
            {
                flow.EnterBattle();
                flow.OnMatchFinished(1);
            }
            Assert(!flow.AdvanceStage(), "Campaign advanced past its last stage", failures);
            Assert(flow.ArcadeStageIndex == flow.TotalArcadeStages - 1 && flow.Profile.ArcadeHighScore == 1000 * flow.TotalArcadeStages,
                "Final stage was missing from the score or still offered continue", failures);
            flow.CurrentEnemyHpRate = 2;
            flow.CurrentEnemyAttackRate = 3;
            flow.StartModeSelection(GameMode.SingleVsPeople);
            Assert(flow.CurrentEnemyAttackRate == 1 && flow.CurrentEnemyHpRate == 1, "Versus inherited campaign multipliers", failures);
        }

        private static void TestJsonRoundtrip(List<string> failures)
        {
            var profile = new SaveProfile { AiLevel = 5, ClassicMode = true, BgmVolume = 0.4f };
            var back = SaveProfile.FromJson(profile.ToJson());
            Assert(back.AiLevel == 5 && back.ClassicMode, "SaveProfile roundtrip failed", failures);
            var invalid = SaveProfile.FromJson("{\"hpRate\":0,\"roundTimeSec\":0,\"aiLevel\":-1,\"arcadeHighScore\":5000}");
            Assert(invalid.HpRate == 1 && invalid.RoundTimeSec == 60 && invalid.AiLevel == 3 && invalid.ArcadeHighScore == 5000,
                "Invalid settings should not prevent a fight or erase the saved score", failures);
            bool rejected = false;
            try { JsonMini.Parse("[?]"); }
            catch (FormatException) { rejected = true; }
            Assert(rejected, "Invalid JSON value was accepted", failures);
        }

        private static void TestTimelineVm(List<string> failures)
        {
            var bundle = new FighterBundleData
            {
                Pack = "test",
                Variants =
                {
                    new FighterVariantData
                    {
                        Id = "test", McId = 1, Speed = 8f, JumpPower = 15f,
                        Hits = { ["k1"] = new HitVo { Id = "k1", Power = 50, HitX = 5, HurtTime = 400 } }
                    }
                },
                Mcs =
                {
                    [1] = new SpriteTimelineData
                    {
                        SpriteId = 1, FrameCount = 10,
                        Frames = { new TimelineFrameData { FrameNumber = 1, Labels = { FighterSpecialFrame.Idle } } }
                    }
                }
            };
            var engine = new MatchEngine(new MatchSetup
            {
                P1Team = { (bundle, "test", null) },
                P2Team = { (bundle, "test", null) }
            });
            var ast = JsonMini.ParseList("[{\"type\":\"call\",\"callee\":{\"type\":\"member\",\"object\":{\"type\":\"ident\",\"name\":\"$mc_ctrler\"},\"property\":\"movePercent\"},\"args\":[{\"type\":\"literal\",\"value\":2},{\"type\":\"literal\",\"value\":0}]}]");
            new TimelineAstVm().Execute(ast, engine.P1);
            Assert(Math.Abs(engine.P1.VecX - 16f) < 0.01f, $"TimelineAstVm movePercent failed: {engine.P1.VecX}", failures);
        }

        private static void TestPhysicsAndMatch(List<string> failures)
        {
            var fBundle = new FighterBundleData
            {
                Pack = "test",
                Variants = { new FighterVariantData { Id = "test", McId = 1, Speed = 8f, JumpPower = 15f } },
                Mcs =
                {
                    [1] = new SpriteTimelineData
                    {
                        SpriteId = 1, FrameCount = 5,
                        Frames =
                        {
                            new TimelineFrameData
                            {
                                FrameNumber = 1, Labels = { FighterSpecialFrame.Idle },
                                Bdmn = new FloatRect(-15, -60, 30, 60),
                                Hits = { ["k1atm"] = new FloatRect(0, -50, 50, 40) }
                            }
                        }
                    }
                }
            };
            var engine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.Training,
                Map = new MapBundleData { Left = 0, Right = 800, Bottom = 600, PlayerBottom = 540, P1X = 300, P1Y = 540, P2X = 320, P2Y = 540 },
                P1Team = { (fBundle, "test", null) },
                P2Team = { (fBundle, "test", null) }
            });
            float hpBefore = engine.P2.Hp;
            engine.StepSimulation(default, default);
            Assert(engine.P2.Hp < hpBefore, $"Expected hitbox overlap damage in MatchEngine step ({engine.P2.Hp} vs {hpBefore})", failures);
        }

        private static void TestHurtBreakExplodeAndReplace(List<string> failures)
        {
            var bleach = MakeTestBundle(0);
            var target = MakeTestBundle(1);
            var engine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.SingleVsPeople,
                Map = new MapBundleData { Left = 0, Right = 960, Bottom = 600, PlayerBottom = 540, P1X = 300, P1Y = 540, P2X = 340, P2Y = 540 },
                P1Team = { (bleach, "v1", null) },
                P2Team = { (target, "v1", null) }
            });
            engine.SkipIntro();
            engine.StepSimulation(default, default);
            engine.P1.Qi = 150f;
            engine.P1.Energy = 80f;
            engine.P1.BeHit(new HitVo { OwnerEntityId = engine.P2.EntityId, Power = 20, HitX = 2, HurtTime = 400 }, new FloatRect(300, 500, 10, 10));
            engine.StepSimulation(new InputSnapshot { Special = true }, default);

            Assert(engine.P1.IsExplodeActive, "Bleach hurt-break should activate EnergyExplode", failures);
            Assert(engine.IsBlackBackPaused, "EnergyExplode should pause world via BlackBackPause", failures);
            Assert(engine.P1.Qi < 100f, $"EnergyExplode should consume 100 Qi (Qi={engine.P1.Qi})", failures);

            for (int i = 0; i < BvnConfig.ExplodePauseFrames; i++)
                engine.StepSimulation(default, default);

            Assert(!engine.IsBlackBackPaused, "BlackBackPause should end after ExplodePauseFrames", failures);
            bool hasResume = false, hasExplode2 = false;
            foreach (var ev in engine.VisualEvents)
            {
                if (ev.Kind == VisualEventKind.BlackBackResume) hasResume = true;
                if (ev.Kind == VisualEventKind.Effect && ev.Id == "explodeSp2") hasExplode2 = true;
            }
            Assert(hasResume && hasExplode2, "BlackBackPause end should emit BlackBackResume and explodeSp2", failures);

            float p2HpBefore = engine.P2.Hp;
            for (int i = 0; i < 8; i++)
                engine.StepSimulation(default, default);
            Assert(engine.P2.Hp < p2HpBefore, $"EnergyExplode active hitbox should hit nearby P2 ({engine.P2.Hp} vs {p2HpBefore})", failures);

            // Naruto Replace Skill ("替身")
            var nEngine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.SingleVsPeople,
                Map = new MapBundleData { Left = 0, Right = 960, Bottom = 600, PlayerBottom = 540, P1X = 200, P1Y = 540, P2X = 500, P2Y = 540 },
                P1Team = { (MakeTestBundle(1), "v1", null) },
                P2Team = { (MakeTestBundle(0), "v1", null) }
            });
            nEngine.SkipIntro();
            nEngine.StepSimulation(default, default);
            nEngine.P1.Qi = 150f;
            nEngine.P1.Energy = 80f;
            nEngine.P1.BeHit(new HitVo { OwnerEntityId = nEngine.P2.EntityId, Power = 20, HitX = 2, HurtTime = 400 }, new FloatRect(200, 500, 10, 10));
            nEngine.StepSimulation(new InputSnapshot { Special = true }, default);

            Assert(nEngine.P1.X > 350f, $"ReplaceSkill should teleport Naruto behind opponent (X={nEngine.P1.X})", failures);
            Assert(!nEngine.P1.IsAllowBeHit, "ReplaceSkill should grant invulnerability frames", failures);
            Assert(nEngine.IsBlackBackPaused, "ReplaceSkill should activate BlackBackPause", failures);
        }

        private static void TestGhostStepAndJump(List<string> failures)
        {
            var b = MakeTestBundle(0);
            var engine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.SingleVsPeople,
                Map = new MapBundleData { Left = 0, Right = 960, Bottom = 600, PlayerBottom = 540, P1X = 300, P1Y = 540, P2X = 500, P2Y = 540 },
                P1Team = { (b, "v1", null) },
                P2Team = { (b, "v1", null) }
            });
            engine.SkipIntro();
            engine.StepSimulation(default, default);

            engine.P1.Qi = 100f;
            engine.P1.Energy = 100f;
            engine.StepSimulation(new InputSnapshot { Down = true, Dash = true }, default);
            Assert(engine.P1.IsGhostStepping && engine.P1.GhostStepType == 0, "Down+Dash with >=60 Qi / >=80 Energy should trigger GhostStep", failures);
            Assert(!engine.P1.IsAllowBeHit, "GhostStep should set IsAllowBeHit=false", failures);
            Assert(Math.Abs(engine.P1.Qi - 40f) < 0.01f, $"GhostStep should cost 60 Qi (Qi={engine.P1.Qi})", failures);

            engine.P1.ResetForRound(300f, 540f, 1, true);
            engine.StepSimulation(default, default);
            engine.P1.Qi = 100f;
            engine.P1.Energy = 100f;
            engine.StepSimulation(new InputSnapshot { Up = true, Dash = true }, default);
            Assert(engine.P1.IsGhostStepping && engine.P1.GhostStepType == 1, "Up+Dash should trigger GhostJump", failures);
            Assert(engine.P1.IsInAir && engine.P1.VecY < 0f, "GhostJump should launch upward into air", failures);
        }

        private static void TestFloorBounceTanAndLie(List<string> failures)
        {
            var b = MakeTestBundle(0);
            var engine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.SingleVsPeople,
                Map = new MapBundleData { Left = 0, Right = 960, Bottom = 600, PlayerBottom = 540, P1X = 100, P1Y = 540, P2X = 500, P2Y = 540 },
                P1Team = { (b, "v1", null) },
                P2Team = { (b, "v1", null) }
            });
            engine.SkipIntro();
            engine.StepSimulation(default, default);
            engine.P2.BeHit(new HitVo
            {
                OwnerEntityId = engine.P1.EntityId,
                OwnerDirect = 1,
                Power = 20,
                HitX = 3f,
                HitY = -10f,
                HitType = HitType.Kan,
                HurtType = FighterHurtType.HurtFly
            }, new FloatRect(500, 500, 10, 10));

            bool sawTan = false, sawDown = false, sawFloorLow = false, sawFloorNormal = false;
            for (int i = 0; i < 120; i++)
            {
                engine.StepSimulation(default, default);
                if (engine.P2.ActionState == FighterActionState.HurtDownTan) sawTan = true;
                if (engine.P2.ActionState == FighterActionState.HurtDown) sawDown = true;
            }
            foreach (var ev in engine.VisualEvents)
            {
                if (ev.Kind == VisualEventKind.Effect && ev.Id == "hit_floor_low") sawFloorLow = true;
                if (ev.Kind == VisualEventKind.Effect && ev.Id == "hit_floor") sawFloorNormal = true;
            }
            Assert(sawTan, "HurtFly should bounce once into HurtDownTan on first floor touch", failures);
            Assert(sawDown, "HurtDownTan should settle into HurtDown on second floor touch", failures);
            Assert(sawFloorLow && sawFloorNormal, "Floor bounce should emit hit_floor_low then hit_floor effects", failures);
        }

        private static void TestSimultaneousHitAndProjectileClash(List<string> failures)
        {
            var hitBundle = MakeTestBundle(0, withIdleHitbox: true);
            var simEngine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.Training,
                Map = new MapBundleData { Left = 0, Right = 960, Bottom = 600, PlayerBottom = 540, P1X = 300, P1Y = 540, P2X = 315, P2Y = 540 },
                P1Team = { (hitBundle, "v1", null) },
                P2Team = { (hitBundle, "v1", null) }
            });
            float p1Hp0 = simEngine.P1.Hp, p2Hp0 = simEngine.P2.Hp;
            simEngine.StepSimulation(default, default);
            Assert(simEngine.P1.Hp < p1Hp0 && simEngine.P2.Hp < p2Hp0,
                $"Simultaneous hit trade failed (P1:{simEngine.P1.Hp}/{p1Hp0}, P2:{simEngine.P2.Hp}/{p2Hp0})", failures);

            // Projectile clash
            var passive = MakeTestBundle(0);
            var clashEngine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.Training,
                Map = new MapBundleData { Left = 0, Right = 960, Bottom = 600, PlayerBottom = 540, P1X = 100, P1Y = 540, P2X = 800, P2Y = 540 },
                P1Team = { (passive, "v1", null) },
                P2Team = { (passive, "v1", null) }
            });
            var bulletTl = new SpriteTimelineData
            {
                SpriteId = 1,
                FrameCount = 5,
                Frames = { new TimelineFrameData { FrameNumber = 1, Hits = { ["bullet"] = new FloatRect(-25, -25, 50, 50) } } }
            };
            var b1 = new ProjectileEntity(clashEngine, 9001, "b1", clashEngine.P1, 1, bulletTl, new HitVo { Id = "b1", Power = 40 }, true)
            {
                X = 300f, Y = 500f, Direct = 1, VecX = 10f, Hp = 40
            };
            var b2 = new ProjectileEntity(clashEngine, 9002, "b2", clashEngine.P2, 2, bulletTl, new HitVo { Id = "b2", Power = 40 }, true)
            {
                X = 320f, Y = 500f, Direct = -1, VecX = -10f, Hp = 80
            };
            clashEngine.Projectiles.Add(b1);
            clashEngine.Projectiles.Add(b2);
            clashEngine.StepSimulation(default, default);

            Assert(!b1.Alive || !b1.Hitting, "Depleted Team 1 projectile should deactivate after clash", failures);
            Assert(b2.Hp == 40, $"Stronger Team 2 projectile should drop to Hp=40 after clash (got {b2.Hp})", failures);
            bool sawHit4 = false;
            foreach (var ev in clashEngine.VisualEvents)
                if (ev.Kind == VisualEventKind.Effect && ev.Id == "hit_4") sawHit4 = true;
            Assert(sawHit4, "Projectile clash should emit hit_4 effect", failures);
        }

        private static void TestMissionAndMusouParsing(List<string> failures)
        {
            string mJson = "{\"level\":[{\"comic_type\":0,\"game_mode\":1,\"stage\":[{\"fighter\":[\"ichigo\"],\"assistant\":\"kon\",\"map\":\"pubu\",\"properties\":{\"attack_rate\":1.25,\"hp_rate\":1.5}}]}]}";
            var missions = MissionCatalogData.FromJson(mJson);
            string musouJson = "{\"id\":\"p1\",\"name\":\"p1_ms\",\"missions\":[{\"id\":\"1\",\"map\":\"pubu\",\"time\":180,\"enemyLevel\":2,\"waves\":[{\"hold\":10,\"enemies\":[{\"id\":\"naruto\",\"amount\":2,\"hp\":300,\"isBoss\":false}]}]}]}";
            var musou = MusouMissionData.ParseAreaJson(musouJson);

            var cat = new CatalogData
            {
                Fighters = { new CatalogVariantEntry { Id = "ichigo", Pack = "ichigo", ComicType = 0, Extracted = true } },
                Assists = { new CatalogVariantEntry { Id = "kon", Pack = "kon", Extracted = true } },
                Maps = { new CatalogMapEntry { Id = "pubu", Pack = "pubu", Extracted = true } }
            };
            cat.FighterById["ichigo"] = cat.Fighters[0];
            cat.AssistById["kon"] = cat.Assists[0];
            cat.MapById["pubu"] = cat.Maps[0];

            var flow = new GameFlowController(cat, new SaveProfile(), null, missions, musou);
            flow.StartModeSelection(GameMode.SingleArcade);
            flow.TrySelectFighter(cat.Fighters[0]);
            flow.TrySelectAssist(cat.Assists[0]);

            Assert(Math.Abs(flow.CurrentEnemyAttackRate - 1.25f) < 0.001f, $"Mission attack_rate failed: {flow.CurrentEnemyAttackRate}", failures);
            Assert(Math.Abs(flow.CurrentEnemyHpRate - 1.5f) < 0.001f, $"Mission hp_rate failed: {flow.CurrentEnemyHpRate}", failures);
            Assert(flow.TotalArcadeStages == 1, $"Expected 1 arcade stage, got {flow.TotalArcadeStages}", failures);
            Assert(musou.Count == 1 && musou[0].Waves.Count == 1, "Musou area json parse failed", failures);
        }

        private static void TestAiHurtBreakInput(List<string> failures)
        {
            var b = MakeTestBundle(0);
            var engine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.SingleVsCpu,
                Map = new MapBundleData { Left = 0, Right = 960, Bottom = 600, PlayerBottom = 540, P1X = 300, P1Y = 540, P2X = 350, P2Y = 540 },
                P1Team = { (b, "v1", null) },
                P2Team = { (b, "v1", null) }
            });
            engine.P2.Qi = 150f;
            engine.P2.Energy = 80f;
            engine.P2.BeHit(new HitVo { OwnerEntityId = engine.P1.EntityId, Power = 20, HitX = 2, HurtTime = 400 }, new FloatRect(350, 500, 10, 10));

            var ai = new FighterAiController(engine.P2, 6, 42);
            bool sawSpecial = false;
            bool sawDashForHurtBreak = false;
            for (int i = 0; i < 20; i++)
            {
                var snap = ai.Decide(engine.P1);
                if (snap.Special) { sawSpecial = true; break; }
                if (snap.Dash) sawDashForHurtBreak = true;
            }
            Assert(sawSpecial && !sawDashForHurtBreak, "AI hurt-break should press Special (O) rather than Dash", failures);
        }

        private static void TestCameraAspectAndEntityLifecycles(List<string> failures)
        {
            // 1. 16:9 viewport framing on a 1000x600 map must zoom in >= 1.066x and never expose bounds
            var map = new MapBundleData
            {
                Id = "muyecun",
                Left = -41.525f,
                Right = 958.475f,
                Bottom = 600f,
                PlayerBottom = 538.45f,
                P1X = 374f,
                P1Y = 538.45f,
                P2X = 637f,
                P2Y = 538.45f,
                Layers =
                {
                    ["map"] = new MapLayerPlacement { Name = "map", X = 0, Y = 379, W = 1000, H = 222 },
                    ["bg"] = new MapLayerPlacement { Name = "bg", X = 0, Y = 0, W = 800, H = 600 }
                }
            };
            var b = MakeTestBundle(0);
            var engine = new MatchEngine(new MatchSetup
            {
                Mode = GameMode.SingleVsPeople,
                Map = map,
                P1Team = { (b, "v1", null) },
                P2Team = { (b, "v1", null) }
            });
            engine.Camera.ViewportAspect = 16f / 9f;
            engine.Camera.SetStageBounds(map);
            engine.Camera.FocusTwo(engine.P1, engine.P2);
            engine.Camera.Update(true);

            float halfH = 300f / engine.Camera.Zoom;
            float halfW = halfH * engine.Camera.ViewportAspect;
            Assert(engine.Camera.GetEffectiveMinZoom() > 1.06f,
                $"16:9 MinZoom on 1000px stage should exceed 1.06 (got {engine.Camera.GetEffectiveMinZoom()})", failures);
            Assert(engine.Camera.CenterX - halfW >= -0.5f && engine.Camera.CenterX + halfW <= 1000.5f,
                $"Camera X frustum exceeded map bounds: [{engine.Camera.CenterX - halfW}, {engine.Camera.CenterX + halfW}]", failures);
            Assert(engine.Camera.CenterY - halfH >= -0.5f && engine.Camera.CenterY + halfH <= 600.5f,
                $"Camera Y frustum exceeded map bounds: [{engine.Camera.CenterY - halfH}, {engine.Camera.CenterY + halfH}]", failures);

            // 2. Non-bullet attacker summons (e.g. Kakashi ninja dog) must auto-remove after playing once
            var atkTl = new SpriteTimelineData
            {
                SpriteId = 353,
                FrameCount = 5,
                Frames =
                {
                    new TimelineFrameData { FrameNumber = 1 },
                    new TimelineFrameData { FrameNumber = 2 },
                    new TimelineFrameData { FrameNumber = 3 },
                    new TimelineFrameData { FrameNumber = 4 },
                    new TimelineFrameData { FrameNumber = 5 }
                }
            };
            var atk = new ProjectileEntity(engine, 9100, "dog", engine.P1, 1, atkTl, null, isBullet: false);
            Assert(!atk.IsLooping, "Non-bullet attacker should not loop by default", failures);
            for (int i = 0; i < 6; i++) atk.RenderAnimate();
            Assert(!atk.Alive, "Non-bullet attacker should despawn cleanly after finishing its timeline", failures);

            // 3. Assister starting with stop() on frame 1 must start on frame 2 and despawn cleanly at end
            var assistBundle = new AssistBundleData
            {
                Pack = "yoruichi",
                Id = "yoruichi",
                Main = new SpriteTimelineData
                {
                    SpriteId = 1,
                    FrameCount = 4,
                    Frames =
                    {
                        new TimelineFrameData { FrameNumber = 1 },
                        new TimelineFrameData { FrameNumber = 2 },
                        new TimelineFrameData { FrameNumber = 3 },
                        new TimelineFrameData { FrameNumber = 4 }
                    },
                    FrameScripts =
                    {
                        [1] = JsonMini.ParseList("[{\"type\":\"call\",\"callee\":{\"type\":\"ident\",\"name\":\"stop\"},\"args\":[]}]")
                    }
                }
            };
            var ast = new AssisterEntity(engine, 9200, engine.P1, assistBundle);
            Assert(ast.CurrentFrame == 2, $"Assister should start at frame 2 matching goFight() (got {ast.CurrentFrame})", failures);
            for (int i = 0; i < 4; i++) ast.RenderAnimate();
            Assert(!ast.Alive, "Assister should finish and despawn at end of timeline", failures);
        }

        private static void TestParityEnhancements(List<string> failures)
        {
            // 1. FrameForms switching (e.g. Byakuya Bankai -> no-sword form 4 -> return form 2)
            var b = MakeTestBundle(0);
            b.Variants[0].StartFrame = 1;
            var tl4 = new SpriteTimelineData
            {
                SpriteId = 1520,
                FrameCount = 3,
                Frames =
                {
                    new TimelineFrameData { FrameNumber = 1, Labels = { "站立" } },
                    new TimelineFrameData { FrameNumber = 2 },
                    new TimelineFrameData { FrameNumber = 3 }
                }
            };
            b.Mcs[1520] = tl4;
            b.FrameForms[4] = new FighterVariantData { Id = "test_f4", StartFrame = 3, McId = 1520, Speed = 4f };
            var mirrorSetup = new MatchSetup
            {
                Mode = GameMode.SingleVsPeople,
                Map = new MapBundleData { P1X = 300, P2X = 336, P1Y = 540, P2Y = 540, PlayerBottom = 540 },
                P1Team = { (b, "v1", null) },
                P2Team = { (b, "v1", null) }
            };
            var eng = new MatchEngine(mirrorSetup);
            Assert(eng.IsSameFighter, "Mirror match should set IsSameFighter", failures);
            eng.P1.CallMethod("parent.gotoAndStop", new List<object> { 4 });
            Assert(eng.P1.ActiveMc.SpriteId == 1520 && eng.P1.Speed == 4f, "parent.gotoAndStop(4) did not switch to FrameForms[4]", failures);
            eng.P1.CallMethod("parent.gotoAndStop", new List<object> { 2 });
            Assert(eng.P1.ActiveMc.SpriteId == b.Variants[0].McId, "parent.gotoAndStop(2) did not restore base variant MC", failures);

            // 2. New CallMethod APIs (loseEnergy, loseHpPercent, addHpPercent, startGlow/endGlow, setAllAct)
            eng.SkipIntro();
            Tick(eng, 1);
            eng.P1.CallMethod("loseEnergy", new List<object> { 25 });
            Assert(eng.P1.Energy == 75f, "loseEnergy did not deduct energy", failures);
            eng.P1.CallMethod("startGlow", new List<object> { 0xFFFF00 });
            Assert(eng.P1.IsGlowActive && eng.P1.GlowColorRgb == 0xFFFF00, "startGlow did not activate glow", failures);
            eng.P1.CallMethod("endGlow", new List<object>());
            Assert(!eng.P1.IsGlowActive, "endGlow did not clear glow", failures);
            eng.P1.CallMethod("setAllAct", new List<object>());
            Assert(!string.IsNullOrEmpty(eng.P1.Action.Attack) && !string.IsNullOrEmpty(eng.P1.Action.Bisha), "setAllAct did not unlock actions", failures);

            // 3. GameFlowController Continue / GameOver / Congratulate / Random resolution / SwapTeamOrder
            var cat = new CatalogData();
            for (int i = 0; i < 4; i++) cat.Fighters.Add(new CatalogVariantEntry { Id = "f" + i, Pack = "p" + i, ComicType = i % 2, Extracted = true });
            cat.Assists.Add(new CatalogVariantEntry { Id = "a0", Pack = "a0", ComicType = 0, Extracted = true });
            cat.Maps.Add(new CatalogMapEntry { Id = "m0", Pack = "m0", Extracted = true });
            var profile = new SaveProfile();
            Assert(profile.Language == "en", "Default SaveProfile language should be 'en'", failures);
            var flow = new GameFlowController(cat, profile);
            flow.StartModeSelection(GameMode.SingleArcade);
            flow.EnsureSelectionsFilled();
            flow.EnterBattle();
            flow.OnMatchFinished(2);
            Assert(flow.Screen == GameScreen.Continue && flow.ContinueCountdownSec == 9, "Arcade loss should enter Continue screen", failures);
            Assert(flow.ContinueFromDefeat() && flow.Screen == GameScreen.Battle, "ContinueFromDefeat should restart battle", failures);
            flow.GoToCongratulate();
            Assert(flow.Screen == GameScreen.Congratulate, "GoToCongratulate should transition cleanly", failures);
            Assert(flow.ResolveRandomFighter("random_bleach")?.ComicType == 0, "random_bleach should resolve to comicType 0", failures);
            Assert(flow.ResolveRandomFighter("random_naruto")?.ComicType == 1, "random_naruto should resolve to comicType 1", failures);
        }
    }
}
