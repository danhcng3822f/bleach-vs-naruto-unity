using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Top-level Unity MonoBehaviour bootstrapping BVN 3.7 catalog/settings,
    /// fixed 60 Hz deterministic MatchEngine steps, StageRenderer, AudioController, and UGUI.
    /// Attached to Main.unity's BvnGameRoot GameObject.
    /// </summary>
    public sealed class BvnGameRoot : MonoBehaviour
    {
        public BvnAssetLoader AssetLoader { get; private set; }
        public AudioController Audio { get; private set; }
        public InputDriver InputDriver { get; private set; }
        public StageRenderer Stage { get; private set; }
        public GameFlowController Flow { get; private set; }
        public MatchEngine Engine { get; private set; }
        public BvnUiManager Ui { get; private set; }

        private float _accumulator;
        private string _savePath;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            _savePath = Path.Combine(Application.persistentDataPath, "bvn_save.json");

            AssetLoader = new BvnAssetLoader();
            var catalog = AssetLoader.LoadCatalog();
            var uiStrings = AssetLoader.LoadUiLocale("zh-CN");
            var missions = AssetLoader.LoadMissions();
            var musouMissions = AssetLoader.LoadMusouMissions("p1");
            AssetLoader.LoadEffects();
            var profile = File.Exists(_savePath)
                ? SaveProfile.FromJson(File.ReadAllText(_savePath))
                : new SaveProfile();

            Audio = new AudioController(transform, AssetLoader);
            Audio.ApplyVolumes(profile.BgmVolume, profile.SfxVolume);
            InputDriver = new InputDriver();

            var cam = Camera.main ?? FindFirstObjectByType<Camera>();
            if (cam == null)
            {
                var cGo = new GameObject("Main Camera");
                cam = cGo.AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            Stage = new StageRenderer(transform, cam, AssetLoader, Audio);
            Flow = new GameFlowController(catalog, profile, uiStrings, missions, musouMissions);
            Ui = new BvnUiManager(this, AssetLoader, Audio);

            Audio.PlayBgm("op.mp3");
            Ui.SyncScreen(Flow, null);
        }

        private void Update()
        {
            if (Flow.Screen == GameScreen.Select && Input.GetKeyDown(KeyCode.Escape))
            {
                Audio.PlayUiBack();
                Flow.GoToModeSelect();
                Ui.SyncScreen(Flow, Engine);
                return;
            }

            if (Flow.Screen == GameScreen.Battle && Engine != null)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    Ui.TogglePause();
                }

                if (!Ui.IsPaused)
                {
                    if (Input.GetKeyDown(KeyCode.Return) && Engine.Phase == MatchPhase.Intro)
                        Engine.SkipIntro();

                    if (Engine.Setup.Mode == GameMode.Training)
                    {
                        if (Input.GetKeyDown(KeyCode.F1)) Engine.CycleTrainingDummyMode();
                        if (Input.GetKeyDown(KeyCode.F2)) Engine.ShowHitboxesOverlay = !Engine.ShowHitboxesOverlay;
                        if (Input.GetKeyDown(KeyCode.F5)) Engine.ResetTrainingPositions();
                    }

                    _accumulator += Time.unscaledDeltaTime;
                    const float fixedDt = 1f / BvnConfig.FpsGame;
                    int maxSteps = 4;
                    while (_accumulator >= fixedDt && maxSteps-- > 0)
                    {
                        _accumulator -= fixedDt;
                        var p1In = InputDriver.SampleP1();
                        var p2In = InputDriver.SampleP2();
                        Engine.StepSimulation(p1In, p2In);
                    }

                    Audio.ConsumeAudioEvents(Engine.AudioEvents);
                    Stage.RenderFrame(Engine);

                    if (Engine.Phase == MatchPhase.MatchEnd)
                    {
                        Ui.SetLastWinnerTeam(Engine.WinnerTeam);
                        Flow.OnMatchFinished(Engine.WinnerTeam);
                        Stage.ClearStage();
                        InputDriver.ClearTouch();
                        Audio.PlayBgm("win.mp3");
                    }
                }
            }

            Ui.SyncScreen(Flow, Engine);
        }

        public void StartBattleFromFlow()
        {
            Flow.EnsureSelectionsFilled();
            var mapId = Flow.SelectedMap != null ? Flow.SelectedMap.Pack : "pubu";
            var map = AssetLoader.LoadMap(mapId);

            var setup = new MatchSetup
            {
                Mode = Flow.SelectedMode,
                Map = map,
                Settings = Flow.Profile,
                ArcadeStageIndex = Flow.ArcadeStageIndex,
                EnemyAttackRate = Flow.CurrentEnemyAttackRate,
                EnemyHpRate = Flow.CurrentEnemyHpRate,
                MusouMission = Flow.CurrentMusouMission
            };

            foreach (var f in Flow.P1FighterPicks)
            {
                var fb = AssetLoader.LoadFighter(f.Pack);
                if (fb != null) setup.P1Team.Add((fb, f.Id, Flow.P1AssistPick));
            }
            foreach (var f in Flow.P2FighterPicks)
            {
                var fb = AssetLoader.LoadFighter(f.Pack);
                if (fb != null) setup.P2Team.Add((fb, f.Id, Flow.P2AssistPick));
            }

            if (Flow.P1AssistPick != null)
            {
                var a1 = AssetLoader.LoadAssist(Flow.P1AssistPick.Pack);
                if (a1 != null) setup.LoadedAssists[Flow.P1AssistPick.Pack] = a1;
            }
            if (Flow.P2AssistPick != null)
            {
                var a2 = AssetLoader.LoadAssist(Flow.P2AssistPick.Pack);
                if (a2 != null) setup.LoadedAssists[Flow.P2AssistPick.Pack] = a2;
            }

            if (Flow.SelectedMode == GameMode.MusouArcade)
            {
                foreach (var cf in Flow.Catalog.Fighters)
                {
                    if (!cf.Extracted) continue;
                    var mb = AssetLoader.LoadFighter(cf.Pack);
                    if (mb != null) setup.MusouWaveFighters.Add(mb);
                }
            }

            Engine = new MatchEngine(setup);
            _accumulator = 0f;
            Stage.BuildStage(Engine);
            Flow.EnterBattle();

            string stageBgm = !string.IsNullOrEmpty(map?.Bgm) ? map.Bgm : "bleach.mp3";
            Audio.PlayBgm(stageBgm);
            Ui.SetPaused(false);
            Ui.SyncScreen(Flow, Engine);
        }

        public void ExitBattleToMenu()
        {
            Stage.ClearStage();
            Engine = null;
            InputDriver.ClearTouch();
            Flow.GoToTitle();
            Audio.PlayBgm("op.mp3");
            Ui.SyncScreen(Flow, null);
        }

        public void SaveSettings()
        {
            Audio.ApplyVolumes(Flow.Profile.BgmVolume, Flow.Profile.SfxVolume);
            try { File.WriteAllText(_savePath, Flow.Profile.ToJson()); }
            catch (Exception) { }
        }
    }
}
