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
        private float _logoTimer = 2.2f;
        private float _continueTickTimer;
        private string _savePath;
        private GameScreen _lastBgmScreen = (GameScreen)(-1);

        private void Awake()
        {
            Application.targetFrameRate = 60;
            _savePath = Path.Combine(Application.persistentDataPath, "bvn_save.json");

            AssetLoader = new BvnAssetLoader();
            var catalog = AssetLoader.LoadCatalog();
            SaveProfile profile;
            try
            {
                profile = File.Exists(_savePath) ? SaveProfile.FromJson(File.ReadAllText(_savePath)) : new SaveProfile();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                Debug.LogWarning($"Could not load {_savePath}, using defaults. {ex.Message}");
                profile = new SaveProfile();
            }
            var uiStrings = AssetLoader.LoadUiLocale(profile.Language);
            var missions = AssetLoader.LoadMissions();
            var musouMissions = AssetLoader.LoadMusouMissions("p1");
            AssetLoader.LoadEffects();

            Audio = new AudioController(transform, AssetLoader);
            Audio.ApplyVolumes(profile.BgmVolume, profile.SfxVolume);
            InputDriver = new InputDriver();
            InputDriver.ApplyBindings(profile);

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

            Flow.GoToLogo();
            _logoTimer = 2.2f;
            SyncScreenBgm(Flow.Screen);
            Ui.SyncScreen(Flow, null);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) SuspendBattle();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SuspendBattle();
        }

        private void SuspendBattle()
        {
            if (Flow?.Screen != GameScreen.Battle) return;
            Ui.SetPaused(true);
            _accumulator = 0;
        }

        private void Update()
        {
            Audio?.Tick();

            if (Flow.Screen == GameScreen.Logo)
            {
                _logoTimer -= Time.unscaledDeltaTime;
                if (_logoTimer <= 0f || Input.anyKeyDown || Input.GetMouseButtonDown(0))
                {
                    Flow.GoToTitle();
                    SyncScreenBgm(Flow.Screen);
                    Ui.SyncScreen(Flow, null);
                }
                return;
            }

            if (Flow.Screen == GameScreen.Continue)
            {
                _continueTickTimer += Time.unscaledDeltaTime;
                if (_continueTickTimer >= 1f)
                {
                    _continueTickTimer = 0f;
                    Flow.ContinueCountdownSec = Mathf.Max(0, Flow.ContinueCountdownSec - 1);
                    if (Flow.ContinueCountdownSec == 0)
                    {
                        Flow.GoToGameOver();
                        Audio.StopBgm();
                        Audio.ConsumeAudioEvents(new List<AudioEvent> { new AudioEvent { PackKind = "Ui", ClipName = "snd_gameover" } });
                    }
                }
            }

            if (Flow.Screen != GameScreen.Battle && Flow.Screen != GameScreen.Title &&
                Flow.Screen != GameScreen.GameOver && Flow.Screen != GameScreen.Congratulate &&
                Input.GetKeyDown(KeyCode.Escape))
            {
                if (Flow.Screen == GameScreen.Settings && Ui.IsRebindingKey)
                {
                    Audio.PlayUiBack();
                    Ui.CancelKeyRebind();
                    Ui.SyncScreen(Flow, Engine);
                    return;
                }
                Audio.PlayUiBack();
                if (Flow.Screen == GameScreen.Select) Flow.GoToModeSelect();
                else if (Flow.Screen == GameScreen.Loading) Flow.StartModeSelection(Flow.SelectedMode);
                else if (Flow.Screen == GameScreen.Victory || Flow.Screen == GameScreen.Continue) ExitBattleToMenu();
                else Flow.GoToTitle();
                SyncScreenBgm(Flow.Screen);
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

                    Ui.SampleTouchPad();
                    InputDriver.Capture();
                    const float fixedDt = 1f / BvnConfig.FpsGame;
                    _accumulator = Mathf.Min(_accumulator + Time.unscaledDeltaTime, 4f * fixedDt);
                    while (_accumulator >= fixedDt)
                    {
                        _accumulator -= fixedDt;
                        Engine.StepSimulation(InputDriver.Player1, InputDriver.Player2);
                        InputDriver.Consume();
                    }

                    Audio.ConsumeAudioEvents(Engine.AudioEvents);
                    Stage.RenderFrame(Engine);

                    if (Engine.Phase == MatchPhase.MatchEnd)
                    {
                        Ui.SetLastWinnerTeam(Engine.WinnerTeam);
                        Flow.OnMatchFinished(Engine.WinnerTeam);
                        if (GameModeUtil.IsArcade(Flow.SelectedMode) || Flow.SelectedMode == GameMode.MusouArcade)
                            SaveSettings();
                        Stage.ClearStage();
                        InputDriver.ClearTouch();
                        _continueTickTimer = 0f;
                        SyncScreenBgm(Flow.Screen);
                    }
                }
            }

            if (_lastBgmScreen != Flow.Screen && Flow.Screen != GameScreen.Battle)
                SyncScreenBgm(Flow.Screen);

            Ui.SyncScreen(Flow, Engine);
        }

        public void SyncScreenBgm(GameScreen screen)
        {
            if (screen == GameScreen.Battle) { _lastBgmScreen = screen; return; }
            _lastBgmScreen = screen;
            switch (screen)
            {
                case GameScreen.Logo:
                case GameScreen.Title:
                case GameScreen.ModeSelect:
                    Audio.PlayBgm("op.mp3");
                    break;
                case GameScreen.Select:
                    Audio.PlayBgm("select.mp3");
                    break;
                case GameScreen.Loading:
                    Audio.PlayBgm("loading.mp3");
                    break;
                case GameScreen.Victory:
                    Audio.PlayBgmOnceThenLoop("win.mp3", "winloop.mp3");
                    break;
                case GameScreen.Continue:
                    Audio.PlayBgm("continue.mp3");
                    break;
                case GameScreen.Congratulate:
                    Audio.PlayBgm("congratulation.mp3");
                    break;
                case GameScreen.Settings:
                case GameScreen.HowToPlay:
                case GameScreen.Credits:
                case GameScreen.MoveList:
                    Audio.PlayBgm("back.mp3");
                    break;
            }
        }

        public void StartLoadingFromFlow()
        {
            Flow.GoToLoading();
            SyncScreenBgm(Flow.Screen);
            Ui.SyncScreen(Flow, null);
        }

        public void ReloadLocale()
        {
            var next = AssetLoader.LoadUiLocale(Flow.Profile.Language);
            Flow.LocalizedUi.Clear();
            foreach (var kv in next) Flow.LocalizedUi[kv.Key] = kv.Value;
        }

        public void ProceedAfterVictory()
        {
            if (Flow.CanContinue && Flow.AdvanceStage())
            {
                StartLoadingFromFlow();
                return;
            }
            if ((GameModeUtil.IsArcade(Flow.SelectedMode) || Flow.SelectedMode == GameMode.MusouArcade) && Flow.LastWinnerTeam == 1)
            {
                Flow.GoToCongratulate();
                SyncScreenBgm(Flow.Screen);
                Ui.SyncScreen(Flow, null);
                return;
            }
            ExitBattleToMenu();
        }

        public void RetryFromContinue()
        {
            if (Flow.ContinueFromDefeat())
            {
                StartBattleFromFlow();
            }
        }

        public void StartBattleFromFlow()
        {
            Stage.ClearStage();
            Engine = null;
            AssetLoader.UnloadMatchAssets();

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
                var neededPacks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (Flow.CurrentMusouMission != null && Flow.CurrentMusouMission.Waves != null)
                {
                    foreach (var wave in Flow.CurrentMusouMission.Waves)
                    {
                        if (wave?.Enemies == null) continue;
                        foreach (var sp in wave.Enemies)
                            if (!string.IsNullOrEmpty(sp?.Id)) neededPacks.Add(sp.Id);
                    }
                }

                foreach (var cf in Flow.Catalog.Fighters)
                {
                    if (!cf.Extracted) continue;
                    if (neededPacks.Count > 0 && !neededPacks.Contains(cf.Pack)) continue;
                    var mb = AssetLoader.LoadFighter(cf.Pack);
                    if (mb != null && !setup.MusouWaveFighters.Contains(mb)) setup.MusouWaveFighters.Add(mb);
                    if (neededPacks.Count == 0 && setup.MusouWaveFighters.Count >= 5) break;
                }
            }

            if (map == null || setup.P1Team.Count != Flow.RequiredTeamSize || setup.P2Team.Count != Flow.RequiredTeamSize ||
                (Flow.P1AssistPick != null && !setup.LoadedAssists.ContainsKey(Flow.P1AssistPick.Pack)) ||
                (Flow.P2AssistPick != null && !setup.LoadedAssists.ContainsKey(Flow.P2AssistPick.Pack)))
            {
                Debug.LogError("Missing battle resources for the selected fighters, assists or stage.");
                Stage.ClearStage();
                Engine = null;
                InputDriver.ClearTouch();
                Flow.StartModeSelection(Flow.SelectedMode);
                Flow.StatusToast = "Missing battle data. Choose a different fighter, assist or stage.";
                Ui.SyncScreen(Flow, null);
                return;
            }

            Engine = new MatchEngine(setup);
            _accumulator = 0f;
            Stage.BuildStage(Engine);
            Flow.EnterBattle();
            _lastBgmScreen = GameScreen.Battle;

            var p1Entry = Flow.P1FighterPicks.Count > 0 ? Flow.P1FighterPicks[0] : null;
            var p2Entry = Flow.P2FighterPicks.Count > 0 ? Flow.P2FighterPicks[0] : null;
            Audio.PlaySmartMatchBgm(map, p1Entry, p2Entry);
            Ui.SetPaused(false);
            Ui.SyncScreen(Flow, Engine);
        }

        public void ExitBattleToMenu()
        {
            Stage.ClearStage();
            Engine = null;
            AssetLoader.UnloadMatchAssets();
            InputDriver.ClearTouch();
            Flow.GoToTitle();
            SyncScreenBgm(Flow.Screen);
            Ui.SyncScreen(Flow, null);
        }

        public void SaveSettings()
        {
            Audio.ApplyVolumes(Flow.Profile.BgmVolume, Flow.Profile.SfxVolume);
            InputDriver?.ApplyBindings(Flow.Profile);
            ReloadLocale();
            try { File.WriteAllText(_savePath, Flow.Profile.ToJson()); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Failed to save {_savePath}. {ex.Message}");
                Flow.StatusToast = "Could not save settings. Check available storage.";
            }
        }
    }
}
