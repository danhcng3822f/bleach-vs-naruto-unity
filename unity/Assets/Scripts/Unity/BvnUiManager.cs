using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Bvn.Core;

namespace Bvn.UnityLayer
{
    /// <summary>
    /// Full programmatic UGUI manager: Title, Mode Select, Character/Assist/Map Select (showing
    /// full 71/45/20 BVN 3.7 catalog with extracted indicators), Battle HUD, Pause, Settings,
    /// Movelist, Victory, and Android virtual multi-touch D-pad + action pad.
    /// Uses LegacyRuntime.ttf exclusively (Unity 6 LTS compatible).
    /// </summary>
    public sealed class BvnUiManager
    {
        private readonly BvnGameRoot _root;
        private readonly BvnAssetLoader _loader;
        private readonly AudioController _audio;
        private readonly Font _font;
        private BvnBitmapFont _bitmapFont;
        private int _lastWinnerTeam = 1;

        private Canvas _canvas;
        private Rect _safeArea;
        private Vector2 _screenSize;
        private RectTransform _safeRoot;
        private GameObject _menuRoot;
        private GameObject _hudRoot;
        private GameObject _pauseRoot;
        private GameObject _trainingControls;
        private GameObject _touchRoot;
        private readonly List<(Image image, Action<bool> set)> _pad = new List<(Image, Action<bool>)>();

        // Battle HUD dynamic widgets
        private Image _p1FaceImg;
        private Image _p2FaceImg;
        private Image _p1HpFill;
        private Image _p1HpTrail;
        private Image _p2HpFill;
        private Image _p2HpTrail;
        private Image _p1QiBaseFill;
        private Image _p1QiFill;
        private Image _p1QiDigitImg;
        private Image _p1AssistFaceImg;
        private Image _p1AssistReadyImg;
        private Image _p2QiBaseFill;
        private Image _p2QiFill;
        private Image _p2QiDigitImg;
        private Image _p2AssistFaceImg;
        private Image _p2AssistReadyImg;
        private Image _p1EnergyFill;
        private Image _p1EnergyLabelImg;
        private Image _p2EnergyFill;
        private Image _p2EnergyLabelImg;
        private readonly Image[] _p1WinOrbs = new Image[2];
        private readonly Image[] _p2WinOrbs = new Image[2];
        private Text _p1NameTxt;
        private Text _p2NameTxt;
        private Text _p1WinsTxt;
        private Text _p2WinsTxt;
        private Text _p1ComboTxt;
        private Text _p2ComboTxt;
        private Transform _p1ComboDigitsRoot;
        private Transform _p2ComboDigitsRoot;
        private Image _p1HitsLabelImg;
        private Image _p2HitsLabelImg;
        private Transform _timerDigitsRoot;
        private Image _timerInfImg;
        private Text _timerTxt;
        private Image _bannerImg;
        private Text _bannerTxt;
        private Text _trainingTxt;
        private Text _inputHistoryTxt;
        private Text _toastTxt;
        private readonly Sprite[] _timeDigits = new Sprite[10];
        private readonly Sprite[] _hitsDigits = new Sprite[10];
        private readonly Sprite[] _qiDigits = new Sprite[4];
        private readonly Sprite[] _qiFillSprites = new Sprite[4];
        private Sprite _energyFillNormalSp;
        private Sprite _energyFillOverloadSp;
        private Sprite _energyLabelBleachSp;
        private Sprite _energyLabelNarutoSp;
        private readonly Dictionary<string, Sprite> _bannerSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private Sprite _winOrbBleachSp;
        private Sprite _winOrbNarutoSp;
        private Sprite _menuBtnBgSp;
        private Sprite _menuBtnActiveSp;

        private GameScreen _builtScreen = (GameScreen)(-1);
        private SelectStep _builtSelectStep = (SelectStep)(-1);
        private int _catalogPage;
        private bool _filterExtractedOnly = true;
        private bool _titleMenuOpen;
        private int _titleSubMenu; // 0 = root, 1 = team, 2 = single
        private bool _pauseMoveListOpen;
        private GameObject _pauseMoveListObj;
        private Transform _continueCountdownRoot;
        private int _rebindingPlayer; // 0 = none, 1 = P1, 2 = P2
        private string _rebindingAction;
        private static readonly string[] KeyActions = { "up", "down", "left", "right", "attack", "jump", "dash", "skill", "super", "special" };
        public bool IsPaused { get; private set; }
        public bool IsRebindingKey => !string.IsNullOrEmpty(_rebindingAction);
        public void CancelKeyRebind() { _rebindingAction = null; _rebindingPlayer = 0; _builtScreen = (GameScreen)(-1); }

        public BvnUiManager(BvnGameRoot root, BvnAssetLoader loader, AudioController audio)
        {
            _root = root;
            _loader = loader;
            _audio = audio;
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _bitmapFont = _loader.LoadBitmapFont();
            BuildCanvasRoot();
        }

        public void SetLastWinnerTeam(int winner) => _lastWinnerTeam = winner > 0 ? winner : 1;

        private void BuildCanvasRoot()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.transform.SetParent(_root.transform, false);
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<StandaloneInputModule>();
            }

            var cGo = new GameObject("BvnCanvas");
            cGo.transform.SetParent(_root.transform, false);
            _canvas = cGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;
            var scaler = cGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            cGo.AddComponent<GraphicRaycaster>();

            _safeRoot = CreatePanel(cGo.transform, "SafeArea", Color.clear).GetComponent<RectTransform>();
            _menuRoot = CreatePanel(_safeRoot, "MenuRoot", Color.clear);
            _hudRoot = CreatePanel(_safeRoot, "HudRoot", Color.clear);
            _pauseRoot = CreatePanel(_safeRoot, "PauseRoot", new Color(0f, 0f, 0f, 0.72f));
            _touchRoot = CreatePanel(_safeRoot, "TouchPad", Color.clear);

            BuildBattleHud();
            BuildPauseOverlay();
            BuildTouchPad();
            _hudRoot.SetActive(false);
            _pauseRoot.SetActive(false);
            _touchRoot.SetActive(false);
        }

        private void FitSafeArea()
        {
            var size = new Vector2(Screen.width, Screen.height);
            var area = Screen.safeArea;
            if (size == _screenSize && area == _safeArea) return;
            if (area.width <= 0 || area.height <= 0 || size.x <= 0 || size.y <= 0) return;
            _screenSize = size;
            _safeArea = area;
            float scale = Mathf.Min(area.width / 1280f, area.height / 720f);
            float canvasScale = Mathf.Min(size.x / 1280f, size.y / 720f);
            _safeRoot.anchorMin = _safeRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _safeRoot.anchoredPosition = (area.center - size * 0.5f) / canvasScale;
            _safeRoot.sizeDelta = area.size / scale;
            _safeRoot.localScale = Vector3.one * (scale / canvasScale);
        }

        public void SyncScreen(GameFlowController flow, MatchEngine engine)
        {
            FitSafeArea();

            // Capture key press while rebinding P1/P2 keys in Settings
            if (flow.Screen == GameScreen.Settings && !string.IsNullOrEmpty(_rebindingAction) && Input.anyKeyDown)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _rebindingAction = null;
                    _rebindingPlayer = 0;
                    _builtScreen = (GameScreen)(-1);
                }
                else
                {
                    foreach (KeyCode kc in Enum.GetValues(typeof(KeyCode)))
                    {
                        if (kc == KeyCode.None || kc >= KeyCode.Mouse0) continue;
                        if (Input.GetKeyDown(kc))
                        {
                            var map = _rebindingPlayer == 2 ? flow.Profile.P2Keys : flow.Profile.P1Keys;
                            map[_rebindingAction] = kc.ToString();
                            _rebindingAction = null;
                            _rebindingPlayer = 0;
                            _root.SaveSettings();
                            _audio.PlayUiConfirm();
                            _builtScreen = (GameScreen)(-1);
                            break;
                        }
                    }
                }
            }

            if (flow.Screen == GameScreen.Title && !_titleMenuOpen &&
                (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.J)))
            {
                _audio.PlayUiConfirm();
                _titleMenuOpen = true;
                _builtScreen = (GameScreen)(-1);
            }

            if (flow.Screen == GameScreen.Select && flow.SelectStage == SelectStep.Ready)
            {
                _root.StartLoadingFromFlow();
                return;
            }

            if (_builtScreen != flow.Screen || (flow.Screen == GameScreen.Select && _builtSelectStep != flow.SelectStage))
            {
                RebuildMenuForScreen(flow);
            }

            if (flow.Screen == GameScreen.Continue && _continueCountdownRoot != null)
            {
                RenderBitmapText(_continueCountdownRoot, flow.ContinueCountdownSec.ToString(), 2.2f, new Color(1f, 0.85f, 0.25f));
            }

            bool inBattle = flow.Screen == GameScreen.Battle;
            _menuRoot.SetActive(!inBattle);
            _hudRoot.SetActive(inBattle);
            _pauseRoot.SetActive(inBattle && IsPaused);
            _trainingControls.SetActive(flow.SelectedMode == GameMode.Training && !_pauseMoveListOpen);
            bool showTouch = inBattle && !IsPaused && !GameModeUtil.IsWatch(flow.SelectedMode) &&
                             (Application.isMobilePlatform || flow.Profile.TouchControlsEnabled);
            _touchRoot.SetActive(showTouch);

            if (inBattle && engine != null)
            {
                UpdateBattleHud(engine);
            }
            if (_toastTxt != null)
            {
                _toastTxt.text = flow.StatusToast ?? "";
            }
        }

        public void TogglePause()
        {
            SetPaused(!IsPaused);
            if (IsPaused) _audio.PlayUiConfirm();
        }

        public void SetPaused(bool paused)
        {
            _root.InputDriver.ClearTouch();
            IsPaused = paused;
            _pauseMoveListOpen = false;
            if (_pauseMoveListObj != null) _pauseMoveListObj.SetActive(false);
            _pauseRoot.SetActive(paused);
            if (paused) _touchRoot.SetActive(false);
        }

        private void RebuildMenuForScreen(GameFlowController flow)
        {
            if (_builtScreen != flow.Screen || (_builtSelectStep != flow.SelectStage && (int)_builtSelectStep >= 0))
                _catalogPage = 0;
            _builtScreen = flow.Screen;
            _builtSelectStep = flow.SelectStage;
            _menuBtnBgSp ??= _loader.LoadUiSprite("menu_btn_bg.png");
            _menuBtnActiveSp ??= _loader.LoadUiSprite("menu_btn_active_bg.png");
            ClearChildren(_menuRoot.transform);
            _toastTxt = null;
            _continueCountdownRoot = null;
            if (flow.Screen == GameScreen.Battle) return;

            switch (flow.Screen)
            {
                case GameScreen.Logo: BuildLogoScreen(); break;
                case GameScreen.Title: BuildTitleScreen(flow); break;
                case GameScreen.ModeSelect: BuildModeScreen(flow); break;
                case GameScreen.Select: BuildSelectScreen(flow); break;
                case GameScreen.Loading: BuildLoadingScreen(flow); break;
                case GameScreen.Settings: BuildSettingsScreen(flow); break;
                case GameScreen.HowToPlay: BuildHowToPlayScreen(flow); break;
                case GameScreen.MoveList: BuildMoveListScreen(flow); break;
                case GameScreen.Credits: BuildCreditsScreen(flow); break;
                case GameScreen.Victory: BuildVictoryScreen(flow); break;
                case GameScreen.Continue: BuildContinueScreen(flow); break;
                case GameScreen.GameOver: BuildGameOverScreen(flow); break;
                case GameScreen.Congratulate: BuildCongratulateScreen(flow); break;
            }
        }

        private void BuildLogoScreen()
        {
            CreateBgSpritePanel(_menuRoot.transform, "LogoBg", "logo_5dplay.png", Color.white, Color.black);
        }

        private string UiText(GameFlowController flow, string key, string fallback)
        {
            return flow?.LocalizedUi != null && flow.LocalizedUi.TryGetValue(key, out var val) && !string.IsNullOrEmpty(val)
                ? val : fallback;
        }

        private Transform CreateBitmapTextNode(Transform parent, string name, string text, Vector2 pos, float scale, Color tint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(10, 10);
            if (_bitmapFont != null)
                _bitmapFont.RenderString(go.transform, text, scale, tint);
            return go.transform;
        }

        private void RenderBitmapText(Transform root, string text, float scale, Color tint)
        {
            if (_bitmapFont != null && root != null)
                _bitmapFont.RenderString(root, text, scale, tint);
        }

        private Button CreateFlashMenuBtn(Transform parent, string label, Vector2 pos, Vector2 size, bool active, Action onClick, bool useZh = false)
        {
            var sp = active ? (_menuBtnActiveSp ?? _menuBtnBgSp) : _menuBtnBgSp;
            Color bgCol = sp != null ? Color.white : (active ? new Color(0.75f, 0.14f, 0.10f, 0.94f) : new Color(0.08f, 0.12f, 0.20f, 0.88f));
            var go = new GameObject("FlashBtn_" + label);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = sp;
            img.color = bgCol;
            if (sp == null) AddOutline(go, new Color(0.95f, 0.78f, 0.24f, 0.65f), 1.4f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            if (!useZh && _bitmapFont != null)
            {
                CreateBitmapTextNode(go.transform, "BLabel", label.ToUpperInvariant(), Vector2.zero, 0.68f, active ? new Color(1f, 0.95f, 0.4f) : Color.white);
            }
            else
            {
                var txtGo = CreateTextObj(go.transform, "Txt", label, Vector2.zero, size - new Vector2(18, 6), 22, active ? new Color(1f, 0.95f, 0.4f) : Color.white, TextAnchor.MiddleCenter);
                AddOutline(txtGo, Color.black, 1.3f);
            }
            return btn;
        }

        private void BuildTitleScreen(GameFlowController flow)
        {
            bool useZh = string.Equals(flow.Profile.Language, "zh-CN", StringComparison.OrdinalIgnoreCase);
            if (!_titleMenuOpen)
            {
                var bgGo = CreateBgSpritePanel(_menuRoot.transform, "CoverBg", "title_cover_bg.png", Color.white, new Color(0.06f, 0.07f, 0.11f, 1f));
                var bgBtn = bgGo.AddComponent<Button>();
                bgBtn.onClick.AddListener(() =>
                {
                    _audio.PlayUiConfirm();
                    _titleMenuOpen = true;
                    _builtScreen = (GameScreen)(-1);
                });
                var logoSp = _loader.LoadUiSprite("title_logo.png");
                if (logoSp != null && _loader.LoadUiSprite("title_cover_bg.png") == null)
                {
                    var lg = CreateHudBox(_menuRoot.transform, "Logo", new Vector2(0, 90), new Vector2(560, 260), Color.white);
                    lg.sprite = logoSp;
                    lg.preserveAspect = true;
                }
                string startHint = UiText(flow, "txt.common.press_start", "PRESS ENTER OR CLICK TO START");
                if (!useZh && _bitmapFont != null)
                    CreateBitmapTextNode(_menuRoot.transform, "PressStart", startHint, new Vector2(0, -230), 0.72f, new Color(1f, 0.92f, 0.35f));
                else
                    CreateBannerText(_menuRoot.transform, startHint, new Vector2(0, -230), 26, new Color(1f, 0.92f, 0.35f));
                return;
            }

            CreateBgSpritePanel(_menuRoot.transform, "Bg", "title_bg.png", Color.white, new Color(0.06f, 0.07f, 0.11f, 1f));
            var tLogoSp = _loader.LoadUiSprite("title_logo.png");
            if (tLogoSp != null)
            {
                var lg = CreateHudBox(_menuRoot.transform, "TitleLogo", new Vector2(-280, 140), new Vector2(460, 210), Color.white);
                lg.sprite = tLogoSp;
                lg.preserveAspect = true;
            }

            float menuX = 290f;
            float y = 175f;
            float step = 58f;
            Vector2 btnSize = new Vector2(310, 48);

            CreateFlashMenuBtn(_menuRoot.transform, UiText(flow, "txt.game_interface.team_play", "TEAM PLAY"), new Vector2(menuX, y), btnSize, _titleSubMenu == 1, () =>
            {
                _audio.PlayUiConfirm();
                _titleSubMenu = _titleSubMenu == 1 ? 0 : 1;
                _builtScreen = (GameScreen)(-1);
            }, useZh);
            CreateFlashMenuBtn(_menuRoot.transform, UiText(flow, "txt.game_interface.single_play", "SINGLE PLAY"), new Vector2(menuX, y - step), btnSize, _titleSubMenu == 2, () =>
            {
                _audio.PlayUiConfirm();
                _titleSubMenu = _titleSubMenu == 2 ? 0 : 2;
                _builtScreen = (GameScreen)(-1);
            }, useZh);
            CreateFlashMenuBtn(_menuRoot.transform, UiText(flow, "txt.game_interface.training", "TRAINING"), new Vector2(menuX, y - step * 2f), btnSize, false, () =>
            {
                _audio.PlayUiConfirm();
                flow.StartModeSelection(GameMode.Training);
            }, useZh);
            CreateFlashMenuBtn(_menuRoot.transform, UiText(flow, "txt.game_interface.how_to_play", "HOW TO PLAY"), new Vector2(menuX, y - step * 3f), btnSize, false, () =>
            {
                _audio.PlayUiConfirm();
                flow.OpenHowToPlay();
            }, useZh);
            CreateFlashMenuBtn(_menuRoot.transform, UiText(flow, "txt.game_interface.option", "OPTION"), new Vector2(menuX, y - step * 4f), btnSize, false, () =>
            {
                _audio.PlayUiConfirm();
                flow.OpenSettings();
            }, useZh);
            CreateFlashMenuBtn(_menuRoot.transform, UiText(flow, "txt.game_interface.credits", "CREDITS"), new Vector2(menuX, y - step * 5f), btnSize, false, () =>
            {
                _audio.PlayUiConfirm();
                flow.OpenCredits();
            }, useZh);

            if (_titleSubMenu == 1 || _titleSubMenu == 2)
            {
                bool isTeam = _titleSubMenu == 1;
                float subX = -30f;
                float subY = isTeam ? y : y - step;
                var subModes = new (string label, GameMode mode)[]
                {
                    (UiText(flow, isTeam ? "txt.game_interface.team_play_acrade" : "txt.game_interface.single_play_acrade", "ARCADE"), isTeam ? GameMode.TeamArcade : GameMode.SingleArcade),
                    (UiText(flow, isTeam ? "txt.game_interface.team_play_vs_people" : "txt.game_interface.single_play_vs_people", "VS PEOPLE"), isTeam ? GameMode.TeamVsPeople : GameMode.SingleVsPeople),
                    (UiText(flow, isTeam ? "txt.game_interface.team_play_vs_CPU" : "txt.game_interface.single_play_vs_CPU", "VS CPU"), isTeam ? GameMode.TeamVsCpu : GameMode.SingleVsCpu),
                    (UiText(flow, isTeam ? "txt.game_interface.team_play_watch" : "txt.game_interface.single_play_watch", "WATCH"), isTeam ? GameMode.TeamWatch : GameMode.SingleWatch),
                };
                for (int i = 0; i < subModes.Length; i++)
                {
                    var sm = subModes[i];
                    CreateFlashMenuBtn(_menuRoot.transform, sm.label, new Vector2(subX, subY - i * 50f), new Vector2(240, 42), true, () =>
                    {
                        _audio.PlayUiConfirm();
                        _titleSubMenu = 0;
                        flow.StartModeSelection(sm.mode);
                    }, useZh);
                }
            }

            CreateBannerText(_menuRoot.transform,
                $"{flow.Catalog.Fighters.FindAll(f => f.Extracted).Count} Fighters  |  {flow.Catalog.Assists.FindAll(a => a.Extracted).Count} Assists  |  {flow.Catalog.Maps.FindAll(m => m.Extracted).Count} Stages",
                new Vector2(0, -322), 14, new Color(0.85f, 0.92f, 1f));
        }

        private void BuildModeScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "title_bg.png", new Color(0.32f, 0.35f, 0.44f, 1f), new Color(0.07f, 0.08f, 0.13f, 1f));
            CreateBannerText(_menuRoot.transform, "SELECT GAME MODE", new Vector2(0, 275), 34, new Color(1f, 0.82f, 0.25f));

            var modes = new (string label, GameMode mode, Color c)[]
            {
                ("TEAM ARCADE (3v3)", GameMode.TeamArcade, new Color(0.68f, 0.22f, 0.14f, 0.94f)),
                ("TEAM 1P vs CPU (3v3)", GameMode.TeamVsCpu, new Color(0.14f, 0.32f, 0.58f, 0.94f)),
                ("TEAM 2P VERSUS (3v3)", GameMode.TeamVsPeople, new Color(0.45f, 0.18f, 0.52f, 0.94f)),
                ("TEAM CPU WATCH", GameMode.TeamWatch, new Color(0.20f, 0.28f, 0.38f, 0.94f)),
                ("SINGLE ARCADE (1v1)", GameMode.SingleArcade, new Color(0.70f, 0.28f, 0.12f, 0.94f)),
                ("SINGLE 1P vs CPU (1v1)", GameMode.SingleVsCpu, new Color(0.14f, 0.38f, 0.62f, 0.94f)),
                ("SINGLE 2P VERSUS (1v1)", GameMode.SingleVsPeople, new Color(0.48f, 0.20f, 0.55f, 0.94f)),
                ("MUSOU WAVE MODE", GameMode.MusouArcade, new Color(0.58f, 0.14f, 0.20f, 0.94f)),
                ("TRAINING DOJO", GameMode.Training, new Color(0.12f, 0.42f, 0.30f, 0.94f))
            };

            for (int i = 0; i < modes.Length; i++)
            {
                int col = i / 5;
                int row = i % 5;
                var m = modes[i];
                CreateMenuBtn(_menuRoot.transform, m.label, new Vector2(-210 + col * 420, 145 - row * 72), new Vector2(360, 54), m.c, () =>
                {
                    _audio.PlayUiConfirm();
                    _catalogPage = 0;
                    flow.StartModeSelection(m.mode);
                });
            }

            CreateMenuBtn(_menuRoot.transform, "BACK TO TITLE", new Vector2(0, -295), new Vector2(240, 44), new Color(0.18f, 0.20f, 0.26f, 0.94f), () => { _audio.PlayUiBack(); flow.GoToTitle(); });
        }

        private void BuildSelectScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "select_bg.png", new Color(0.55f, 0.62f, 0.78f, 1f), new Color(0.06f, 0.08f, 0.12f, 1f));
            string stepTitle = flow.SelectStage switch
            {
                SelectStep.P1Fighter => $"P1 SELECT FIGHTER ({flow.P1FighterPicks.Count}/{flow.RequiredTeamSize})",
                SelectStep.P1Assist => "P1 SELECT ASSIST PARTNER",
                SelectStep.P2Fighter => $"P2 SELECT FIGHTER ({flow.P2FighterPicks.Count}/{flow.RequiredTeamSize})",
                SelectStep.P2Assist => "P2 SELECT ASSIST PARTNER",
                SelectStep.Map => "SELECT BATTLE STAGE",
                _ => "READY TO FIGHT!"
            };
            CreateBannerText(_menuRoot.transform, stepTitle, new Vector2(0, 322), 28, new Color(1f, 0.85f, 0.25f));

            // Selected fighter preview badges (face_big + quote)
            BuildSelectPreview(flow.P1FighterPicks.Count > 0 ? flow.P1FighterPicks[flow.P1FighterPicks.Count - 1] : null, new Vector2(-565, 275), true);
            BuildSelectPreview(flow.P2FighterPicks.Count > 0 ? flow.P2FighterPicks[flow.P2FighterPicks.Count - 1] : null, new Vector2(565, 275), false);

            string p1Str = flow.P1FighterPicks.Count > 0 ? string.Join(", ", flow.P1FighterPicks.ConvertAll(x => x.GetDisplayName(flow.Profile.Language))) : "-";
            string p2Str = flow.P2FighterPicks.Count > 0 ? string.Join(", ", flow.P2FighterPicks.ConvertAll(x => x.GetDisplayName(flow.Profile.Language))) : "-";
            CreateBannerText(_menuRoot.transform,
                $"P1: [{p1Str}] + {flow.P1AssistPick?.GetDisplayName(flow.Profile.Language) ?? "-"}   |   P2: [{p2Str}] + {flow.P2AssistPick?.GetDisplayName(flow.Profile.Language) ?? "-"}   |   Stage: {flow.SelectedMap?.GetDisplayName(flow.Profile.Language) ?? "-"}",
                new Vector2(0, 286), 14, new Color(0.85f, 0.92f, 1f));

            if (flow.SelectStage != SelectStep.Ready)
            {
                CreateMenuBtn(_menuRoot.transform, _filterExtractedOnly ? "SHOW FULL CATALOG" : "SHOW PLAYABLE ONLY",
                    new Vector2(0, 244), new Vector2(260, 38), new Color(0.14f, 0.24f, 0.38f, 0.94f), () =>
                    {
                        _filterExtractedOnly = !_filterExtractedOnly;
                        _catalogPage = 0;
                        _builtSelectStep = (SelectStep)(-1);
                    });
            }

            if (flow.SelectStage == SelectStep.Ready)
            {
                return;
            }
            else if (flow.SelectStage == SelectStep.Map)
            {
                BuildMapGrid(flow);
            }
            else if (flow.SelectStage == SelectStep.P1Assist || flow.SelectStage == SelectStep.P2Assist)
            {
                BuildVariantGrid(flow, flow.Catalog.Assists, "Assists", false);
            }
            else
            {
                BuildVariantGrid(flow, flow.Catalog.Fighters, "Fighters", true);
            }

            var toastGo = CreateTextObj(_menuRoot.transform, "Toast", "", new Vector2(0, -290), new Vector2(960, 32), 16, new Color(1f, 0.45f, 0.35f), TextAnchor.MiddleCenter);
            _toastTxt = toastGo.GetComponent<Text>();

            if (flow.SelectStage != SelectStep.Ready)
            {
                CreateMenuBtn(_menuRoot.transform, "RANDOM", new Vector2(140, -320), new Vector2(160, 40), new Color(0.45f, 0.24f, 0.56f, 0.94f), () =>
                {
                    _audio.PlayUiConfirm();
                    if (flow.SelectStage == SelectStep.Map)
                    {
                        var rm = flow.ResolveRandomMap();
                        if (rm != null) flow.TrySelectMap(rm);
                    }
                    else if (flow.SelectStage == SelectStep.P1Assist || flow.SelectStage == SelectStep.P2Assist)
                    {
                        var ra = flow.ResolveRandomAssist("random");
                        if (ra != null) flow.TrySelectAssist(ra);
                    }
                    else
                    {
                        var rf = flow.ResolveRandomFighter("random");
                        if (rf != null) flow.TrySelectFighter(rf);
                    }
                    _builtSelectStep = (SelectStep)(-1);
                });
                CreateMenuBtn(_menuRoot.transform, "AUTO-PICK REMAINING", new Vector2(390, -320), new Vector2(240, 40), new Color(0.14f, 0.42f, 0.30f, 0.94f), () =>
                {
                    _audio.PlayUiConfirm();
                    flow.EnsureSelectionsFilled();
                    _root.StartLoadingFromFlow();
                });
            }
            CreateMenuBtn(_menuRoot.transform, "BACK", new Vector2(-460, -320), new Vector2(180, 40), new Color(0.22f, 0.24f, 0.30f, 0.94f), () =>
            {
                _audio.PlayUiBack();
                flow.GoToTitle();
            });
        }

        private void BuildLoadingScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "loading_fight_bg.png", Color.white, new Color(0.05f, 0.06f, 0.10f, 1f));
            var selUiSp = _loader.LoadUiSprite("loading_select_ui.png");
            if (selUiSp != null)
            {
                var panel = CreateHudBox(_menuRoot.transform, "OrderBar", new Vector2(0, -100), new Vector2(960, 120), Color.white);
                panel.sprite = selUiSp;
                panel.preserveAspect = true;
            }

            CreateBitmapTextNode(_menuRoot.transform, "VsTxt", "VS", new Vector2(0, 110), 2.0f, new Color(1f, 0.85f, 0.22f));

            // P1 team cards (click teammate to swap order into slot 1!)
            for (int i = 0; i < flow.P1FighterPicks.Count; i++)
            {
                int idx = i;
                var f = flow.P1FighterPicks[i];
                Vector2 pos = new Vector2(-430 + i * 130, 110 - (i > 0 ? 110 : 0));
                Vector2 sz = i == 0 ? new Vector2(170, 190) : new Vector2(110, 120);
                var btn = CreateMenuBtn(_menuRoot.transform, "", pos, sz, new Color(0.08f, 0.14f, 0.24f, 0.90f), () =>
                {
                    if (idx > 0)
                    {
                        _audio.PlayUiMove();
                        flow.SwapTeamOrder(1, 0, idx);
                        _builtScreen = (GameScreen)(-1);
                    }
                }, i == 0 ? new Color(0.25f, 0.85f, 1f, 0.95f) : new Color(0.45f, 0.55f, 0.65f, 0.7f));
                var faceFile = f.Faces.TryGetValue("face_big", out var fb) ? fb : (f.Faces.TryGetValue("face", out var fn) ? fn : null);
                var sp = _loader.LoadFaceSprite("Fighters", f.Pack, faceFile);
                if (sp != null)
                {
                    var im = CreateHudBox(btn.transform, "Face", new Vector2(0, 12), sz - new Vector2(16, 40), Color.white);
                    im.sprite = sp; im.preserveAspect = true;
                }
                var ordSp = _loader.LoadUiSprite($"loading_order_{Math.Min(3, i + 1)}.png");
                if (ordSp != null)
                {
                    var oi = CreateHudBox(btn.transform, "Ord", new Vector2(0, -sz.y * 0.5f + 16), new Vector2(60, 26), Color.white);
                    oi.sprite = ordSp; oi.preserveAspect = true;
                }
                else
                {
                    CreateTextObj(btn.transform, "Lbl", $"{i + 1}. {f.GetDisplayName(flow.Profile.Language)}", new Vector2(0, -sz.y * 0.5f + 16), new Vector2(sz.x - 8, 28), 12, Color.white, TextAnchor.MiddleCenter);
                }
            }

            // P2 team preview
            for (int i = 0; i < flow.P2FighterPicks.Count; i++)
            {
                var f = flow.P2FighterPicks[i];
                Vector2 pos = new Vector2(430 - i * 130, 110 - (i > 0 ? 110 : 0));
                Vector2 sz = i == 0 ? new Vector2(170, 190) : new Vector2(110, 120);
                var box = CreateHudBox(_menuRoot.transform, $"P2Card_{i}", pos, sz, new Color(0.20f, 0.08f, 0.12f, 0.90f));
                var faceFile = f.Faces.TryGetValue("face_big", out var fb) ? fb : (f.Faces.TryGetValue("face", out var fn) ? fn : null);
                var sp = _loader.LoadFaceSprite("Fighters", f.Pack, faceFile);
                if (sp != null)
                {
                    var im = CreateHudBox(box.transform, "Face", new Vector2(0, 12), sz - new Vector2(16, 40), Color.white);
                    im.sprite = sp; im.preserveAspect = true;
                }
                CreateTextObj(box.transform, "Lbl", f.GetDisplayName(flow.Profile.Language), new Vector2(0, -sz.y * 0.5f + 16), new Vector2(sz.x - 8, 28), 12, Color.white, TextAnchor.MiddleCenter);
            }

            if (flow.RequiredTeamSize > 1)
                CreateBannerText(_menuRoot.transform, "Click teammate cards on P1 side to reorder fighters", new Vector2(0, -170), 15, new Color(0.85f, 0.95f, 1f));
            CreateBannerText(_menuRoot.transform, $"STAGE: {flow.SelectedMap?.GetDisplayName(flow.Profile.Language) ?? "-"}", new Vector2(0, 230), 20, Color.white);

            CreateFlashMenuBtn(_menuRoot.transform, "FIGHT!", new Vector2(0, -245), new Vector2(300, 56), true, () =>
            {
                _audio.PlayUiConfirm();
                _root.StartBattleFromFlow();
            });
            CreateMenuBtn(_menuRoot.transform, "BACK", new Vector2(-460, -305), new Vector2(160, 40), new Color(0.24f, 0.24f, 0.30f), () =>
            {
                _audio.PlayUiBack();
                flow.StartModeSelection(flow.SelectedMode);
            });
        }

        private void BuildSelectPreview(CatalogVariantEntry entry, Vector2 pos, bool isLeft)
        {
            if (entry == null) return;
            string faceFile = null;
            if (!entry.Faces.TryGetValue("face_big", out faceFile))
                entry.Faces.TryGetValue("face", out faceFile);
            var sp = _loader.LoadFaceSprite("Fighters", entry.Pack, faceFile);
            if (sp != null)
            {
                var box = CreateHudBox(_menuRoot.transform, isLeft ? "P1Prev" : "P2Prev", pos, new Vector2(68, 68), Color.white);
                box.sprite = sp;
                box.preserveAspect = true;
            }
            if (entry.Says != null && entry.Says.Count > 0)
            {
                CreateTextObj(_menuRoot.transform, isLeft ? "P1Quote" : "P2Quote", entry.Says[0],
                    new Vector2(isLeft ? -360 : 360, 245), new Vector2(280, 32), 12,
                    new Color(0.9f, 0.95f, 1f), isLeft ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            }
        }

        private void BuildVariantGrid(GameFlowController flow, List<CatalogVariantEntry> items, string kindDir, bool isFighter)
        {
            var filtered = new List<CatalogVariantEntry>();
            foreach (var it in items) if (it.Extracted) filtered.Add(it);
            if (!_filterExtractedOnly)
                foreach (var it in items) if (!it.Extracted) filtered.Add(it);

            int perPage = 24;
            int totalPages = Math.Max(1, (filtered.Count + perPage - 1) / perPage);
            _catalogPage = Mathf.Clamp(_catalogPage, 0, totalPages - 1);
            int start = _catalogPage * perPage;
            int end = Math.Min(filtered.Count, start + perPage);

            for (int idx = start; idx < end; idx++)
            {
                int local = idx - start;
                int col = local % 6;
                int row = local / 6;
                var entry = filtered[idx];
                Vector2 pos = new Vector2(-475 + col * 190, 165 - row * 102);

                Color cardBg = entry.Extracted ? new Color(0.09f, 0.17f, 0.28f, 0.94f) : new Color(0.08f, 0.09f, 0.13f, 0.90f);
                var btn = CreateMenuBtn(_menuRoot.transform, "", pos, new Vector2(176, 90), cardBg, () =>
                {
                    var step = flow.SelectStage;
                    bool ok = isFighter ? flow.TrySelectFighter(entry) : flow.TrySelectAssist(entry);
                    if (!ok) { _audio.PlayUiBack(); return; }
                    _audio.PlayUiConfirm();
                    if (step == flow.SelectStage) _builtSelectStep = (SelectStep)(-1);
                }, entry.Extracted ? new Color(0.16f, 0.72f, 0.92f, 0.85f) : new Color(0.25f, 0.27f, 0.34f, 0.65f));

                if (entry.Faces.TryGetValue("face", out var faceFile))
                {
                    var sp = _loader.LoadFaceSprite(kindDir, entry.Pack, faceFile);
                    if (sp != null)
                    {
                        var imgGo = new GameObject("Face");
                        imgGo.transform.SetParent(btn.transform, false);
                        var rt = imgGo.AddComponent<RectTransform>();
                        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                        rt.anchoredPosition = new Vector2(-52, 0);
                        rt.sizeDelta = new Vector2(56, 56);
                        var im = imgGo.AddComponent<Image>();
                        im.sprite = sp;
                        im.preserveAspect = true;
                        if (!entry.Extracted) im.color = new Color(0.55f, 0.55f, 0.55f, 0.85f);
                    }
                }

                string badge = entry.Extracted ? "" : " (locked)";
                Color txtC = entry.Extracted ? new Color(0.95f, 0.98f, 1f) : new Color(0.58f, 0.62f, 0.68f);
                CreateTextObj(btn.transform, "Name", $"{entry.GetDisplayName(flow.Profile.Language)}{badge}", new Vector2(35, 0), new Vector2(102, 82), 13, txtC, TextAnchor.MiddleLeft);
            }

            BuildPaginationButtons(totalPages, $"Page {_catalogPage + 1}/{totalPages} ({filtered.Count} entries)");
        }

        private void BuildPaginationButtons(int totalPages, string summary)
        {
            if (totalPages <= 1) return;
            CreateBannerText(_menuRoot.transform, summary, new Vector2(0, -245), 16, Color.white);
            var arrowSp = _loader.LoadUiSprite("select_arrow.png");
            var prevBtn = CreateMenuBtn(_menuRoot.transform, arrowSp == null ? "< PREV" : "PREV", new Vector2(-190, -245), new Vector2(120, 34), new Color(0.14f, 0.20f, 0.30f, 0.94f), () => { _catalogPage = Math.Max(0, _catalogPage - 1); _builtSelectStep = (SelectStep)(-1); });
            var nextBtn = CreateMenuBtn(_menuRoot.transform, arrowSp == null ? "NEXT >" : "NEXT", new Vector2(190, -245), new Vector2(120, 34), new Color(0.14f, 0.20f, 0.30f, 0.94f), () => { _catalogPage = Math.Min(totalPages - 1, _catalogPage + 1); _builtSelectStep = (SelectStep)(-1); });
            if (arrowSp != null)
            {
                var pI = CreateHudBox(prevBtn.transform, "Arr", new Vector2(-42, 0), new Vector2(18, 18), Color.white);
                pI.sprite = arrowSp; pI.rectTransform.localScale = new Vector3(-1, 1, 1);
                var nI = CreateHudBox(nextBtn.transform, "Arr", new Vector2(42, 0), new Vector2(18, 18), Color.white);
                nI.sprite = arrowSp;
            }
        }

        private void BuildMapGrid(GameFlowController flow)
        {
            var maps = new List<CatalogMapEntry>();
            foreach (var m in flow.Catalog.Maps)
                if (!_filterExtractedOnly || m.Extracted) maps.Add(m);
            maps.Sort((a, b) => b.Extracted.CompareTo(a.Extracted));

            int perPage = 12;
            int totalPages = Math.Max(1, (maps.Count + perPage - 1) / perPage);
            _catalogPage = Mathf.Clamp(_catalogPage, 0, totalPages - 1);
            int start = _catalogPage * perPage;
            int end = Math.Min(maps.Count, start + perPage);

            for (int idx = start; idx < end; idx++)
            {
                int local = idx - start;
                int col = local % 4;
                int row = local / 4;
                var m = maps[idx];
                Vector2 pos = new Vector2(-390 + col * 260, 145 - row * 135);
                Color bg = m.Extracted ? new Color(0.09f, 0.18f, 0.28f, 0.94f) : new Color(0.08f, 0.09f, 0.13f, 0.90f);
                var btn = CreateMenuBtn(_menuRoot.transform, "", pos, new Vector2(240, 118), bg, () =>
                {
                    if (flow.TrySelectMap(m)) _audio.PlayUiConfirm(); else _audio.PlayUiBack();
                }, m.Extracted ? new Color(0.16f, 0.72f, 0.92f, 0.85f) : new Color(0.25f, 0.27f, 0.34f, 0.65f));

                var sp = _loader.LoadMapPreviewSprite(m.Pack);
                if (sp != null)
                {
                    var imgGo = new GameObject("Prev");
                    imgGo.transform.SetParent(btn.transform, false);
                    var rt = imgGo.AddComponent<RectTransform>();
                    rt.anchoredPosition = new Vector2(0, 12);
                    rt.sizeDelta = new Vector2(190, 74);
                    var im = imgGo.AddComponent<Image>();
                    im.sprite = sp;
                    im.preserveAspect = true;
                    if (!m.Extracted) im.color = new Color(0.55f, 0.55f, 0.55f, 0.85f);
                }
                CreateTextObj(btn.transform, "Lbl", $"{m.GetDisplayName(flow.Profile.Language)} {(m.Extracted ? "" : "[LOCKED]")}", new Vector2(0, -40), new Vector2(226, 26), 13, Color.white, TextAnchor.MiddleCenter);
            }

            BuildPaginationButtons(totalPages, $"Page {_catalogPage + 1}/{totalPages} ({maps.Count} maps)");
        }

        private void BuildSettingsScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "setting_bg.png", new Color(0.55f, 0.60f, 0.70f, 1f), new Color(0.07f, 0.08f, 0.12f, 1f));
            CreateBannerText(_menuRoot.transform, UiText(flow, "txt.game_interface.option", "GAME SETTINGS"), new Vector2(0, 310), 32, new Color(1f, 0.82f, 0.25f));
            var p = flow.Profile;

            float lx = -310f;
            CreateMenuBtn(_menuRoot.transform, $"AI LEVEL: {p.AiLevel}/6", new Vector2(lx, 210), new Vector2(340, 44), new Color(0.20f, 0.32f, 0.48f), () => { p.AiLevel = (p.AiLevel % 6) + 1; _root.SaveSettings(); _builtScreen = (GameScreen)(-1); });
            CreateMenuBtn(_menuRoot.transform, $"KEY MODE: {(p.ClassicMode ? "CLASSIC" : "NORMAL")}", new Vector2(lx, 155), new Vector2(340, 44), new Color(0.20f, 0.32f, 0.48f), () => { p.ClassicMode = !p.ClassicMode; _root.SaveSettings(); _builtScreen = (GameScreen)(-1); });
            CreateMenuBtn(_menuRoot.transform, $"ROUND TIME: {(p.RoundTimeSec < 0 ? "UNLIMITED" : p.RoundTimeSec + "s")}", new Vector2(lx, 100), new Vector2(340, 44), new Color(0.20f, 0.32f, 0.48f), () =>
            {
                p.RoundTimeSec = p.RoundTimeSec == 60 ? 90 : (p.RoundTimeSec == 90 ? -1 : (p.RoundTimeSec == -1 ? 30 : 60));
                _root.SaveSettings(); _builtScreen = (GameScreen)(-1);
            });
            CreateMenuBtn(_menuRoot.transform, $"HP RATE: {p.HpRate:0.0}x", new Vector2(lx, 45), new Vector2(340, 44), new Color(0.20f, 0.32f, 0.48f), () =>
            {
                p.HpRate = p.HpRate >= 2.9f ? 1f : p.HpRate + 1f;
                _root.SaveSettings(); _builtScreen = (GameScreen)(-1);
            });
            CreateMenuBtn(_menuRoot.transform, $"BGM VOLUME: {Mathf.RoundToInt(p.BgmVolume * 100)}%", new Vector2(lx, -10), new Vector2(340, 44), new Color(0.20f, 0.32f, 0.48f), () =>
            {
                p.BgmVolume = p.BgmVolume >= 0.95f ? 0f : Mathf.Min(1f, p.BgmVolume + 0.25f);
                _root.SaveSettings(); _builtScreen = (GameScreen)(-1);
            });
            CreateMenuBtn(_menuRoot.transform, $"SFX VOLUME: {Mathf.RoundToInt(p.SfxVolume * 100)}%", new Vector2(lx, -65), new Vector2(340, 44), new Color(0.20f, 0.32f, 0.48f), () =>
            {
                p.SfxVolume = p.SfxVolume >= 0.95f ? 0f : Mathf.Min(1f, p.SfxVolume + 0.25f);
                _root.SaveSettings(); _builtScreen = (GameScreen)(-1);
            });
            CreateMenuBtn(_menuRoot.transform, $"LANGUAGE: {(p.Language == "zh-CN" ? "中文" : "ENGLISH")}", new Vector2(lx, -120), new Vector2(340, 44), new Color(0.22f, 0.38f, 0.32f), () =>
            {
                p.Language = p.Language == "zh-CN" ? "en" : "zh-CN";
                _root.SaveSettings(); _builtScreen = (GameScreen)(-1);
            });
            CreateMenuBtn(_menuRoot.transform, $"TOUCH PAD: {(p.TouchControlsEnabled ? "ON" : "AUTO / OFF")}", new Vector2(lx, -175), new Vector2(340, 44), new Color(0.20f, 0.32f, 0.48f), () =>
            {
                p.TouchControlsEnabled = !p.TouchControlsEnabled;
                _root.SaveSettings(); _builtScreen = (GameScreen)(-1);
            });

            // P1 / P2 Key Config Panel
            CreateBannerText(_menuRoot.transform, "KEY CONFIG (click to rebind)", new Vector2(220, 232), 20, new Color(0.9f, 0.95f, 1f));
            for (int i = 0; i < KeyActions.Length; i++)
            {
                string act = KeyActions[i];
                float ry = 190f - i * 38f;
                string k1 = p.P1Keys.TryGetValue(act, out var v1) ? v1 : "-";
                string k2 = p.P2Keys.TryGetValue(act, out var v2) ? v2 : "-";
                CreateMenuBtn(_menuRoot.transform, $"P1 {act.ToUpperInvariant()}: {k1}", new Vector2(115, ry), new Vector2(215, 32), new Color(0.12f, 0.20f, 0.32f), () =>
                {
                    _rebindingPlayer = 1; _rebindingAction = act; _builtScreen = (GameScreen)(-1);
                });
                CreateMenuBtn(_menuRoot.transform, $"P2 {act.ToUpperInvariant()}: {k2}", new Vector2(345, ry), new Vector2(215, 32), new Color(0.28f, 0.14f, 0.20f), () =>
                {
                    _rebindingPlayer = 2; _rebindingAction = act; _builtScreen = (GameScreen)(-1);
                });
            }
            CreateMenuBtn(_menuRoot.transform, "DEFAULT KEYS", new Vector2(230, -210), new Vector2(220, 38), new Color(0.32f, 0.26f, 0.16f), () =>
            {
                p.P1Keys = SaveProfile.CreateDefaultP1Keys();
                p.P2Keys = SaveProfile.CreateDefaultP2Keys();
                _root.SaveSettings(); _builtScreen = (GameScreen)(-1);
            });

            if (!string.IsNullOrEmpty(_rebindingAction))
            {
                var dlgSp = _loader.LoadUiSprite("setting_key_dialog.png");
                var dlg = CreateHudBox(_menuRoot.transform, "KeyDlg", Vector2.zero, new Vector2(480, 140), dlgSp != null ? Color.white : new Color(0.05f, 0.08f, 0.14f, 0.96f));
                dlg.sprite = dlgSp;
                CreateTextObj(dlg.transform, "Msg", $"PRESS ANY KEY FOR P{_rebindingPlayer} [{_rebindingAction.ToUpperInvariant()}]\n(ESC to cancel)", Vector2.zero, new Vector2(440, 100), 20, new Color(1f, 0.9f, 0.3f), TextAnchor.MiddleCenter);
            }

            CreateMenuBtn(_menuRoot.transform, UiText(flow, "txt.common.back", "BACK"), new Vector2(0, -285), new Vector2(220, 44), new Color(0.32f, 0.32f, 0.38f), () =>
            {
                _rebindingAction = null; _rebindingPlayer = 0;
                _audio.PlayUiBack(); flow.GoToTitle();
            });
        }

        private void BuildHowToPlayScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "howtoplay_bg.png", Color.white, new Color(0.06f, 0.08f, 0.12f, 1f));
            var mvSp = _loader.LoadUiSprite("movelist.jpg");
            if (mvSp != null)
            {
                var mvImg = CreateHudBox(_menuRoot.transform, "MoveListArt", new Vector2(0, 20), new Vector2(840, 440), Color.white);
                mvImg.sprite = mvSp;
                mvImg.preserveAspect = true;
            }
            CreateMenuBtn(_menuRoot.transform, UiText(flow, "txt.common.back", "BACK"), new Vector2(0, -285), new Vector2(220, 44), new Color(0.32f, 0.32f, 0.38f), () => { _audio.PlayUiBack(); flow.GoToTitle(); });
        }

        private void BuildMoveListScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "setting_bg.png", new Color(0.35f, 0.40f, 0.50f, 1f), new Color(0.06f, 0.08f, 0.12f, 1f));
            CreateBannerText(_menuRoot.transform, "CONTROLS & MOVE LIST", new Vector2(0, 305), 30, new Color(1f, 0.82f, 0.25f));
            var mvSp = _loader.LoadUiSprite("movelist.jpg");
            if (mvSp != null)
            {
                var mvImg = CreateHudBox(_menuRoot.transform, "MoveListArt", new Vector2(0, 55), new Vector2(820, 390), Color.white);
                mvImg.sprite = mvSp;
                mvImg.preserveAspect = true;
            }
            string txt =
                "P1: Move W/A/S/D | Atk J | Jmp K | Dash L | Skill U | Super I (1-3 Qi) | Assist/Burst Escape O | Bankai P\n" +
                "Ghost Step (S+L) / Ghost Jump (W+L): 60 Qi + 80 Eng | Training: F1 Dummy | F2 Hitbox | F5 Reset";
            CreateTextObj(_menuRoot.transform, "ControlsTxt", txt, new Vector2(0, -195), new Vector2(1060, 72), 16, new Color(0.92f, 0.96f, 1f), TextAnchor.MiddleCenter);
            CreateMenuBtn(_menuRoot.transform, "BACK", new Vector2(0, -285), new Vector2(220, 46), new Color(0.32f, 0.32f, 0.38f), () => { _audio.PlayUiBack(); flow.GoToTitle(); });
        }

        private void BuildCreditsScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "title_bg.png", new Color(0.30f, 0.34f, 0.42f, 1f), new Color(0.06f, 0.07f, 0.11f, 1f));
            CreateBannerText(_menuRoot.transform, UiText(flow, "txt.game_interface.credits", "CREDITS"), new Vector2(0, 250), 34, new Color(1f, 0.82f, 0.25f));
            string body = UiText(flow, "txt.credits_stage.body",
                "Original Game: 5DPLAY / JianYu — Bleach vs Naruto v3.7\nWeb Target Reference: narutovsbleach.com\nUnity 6 LTS Port: Pure C# Deterministic Core + Official SWF/AS3 Pipeline");
            body = body.Replace("<br>", "\n").Replace("<br/>", "\n");
            CreateTextObj(_menuRoot.transform, "Creds", body, new Vector2(0, 20), new Vector2(960, 280), 20, Color.white, TextAnchor.MiddleCenter);
            CreateMenuBtn(_menuRoot.transform, UiText(flow, "txt.common.back", "BACK"), new Vector2(0, -240), new Vector2(220, 46), new Color(0.32f, 0.32f, 0.38f), () => { _audio.PlayUiBack(); flow.GoToTitle(); });
        }

        private void BuildVictoryScreen(GameFlowController flow)
        {
            bool p1Won = _lastWinnerTeam == 1;
            var bgGo = CreateBgSpritePanel(_menuRoot.transform, "Bg", "winner_bg.png",
                new Color(0.90f, 0.90f, 0.95f, 1f), new Color(0.06f, 0.06f, 0.10f, 0.96f));
            bgGo.transform.localScale = new Vector3(1.06f, 1.06f, 1f);

            bool arcadeMore = flow.CanContinue;
            CreateBannerText(_menuRoot.transform, arcadeMore ? $"STAGE CLEAR! NEXT: STAGE {flow.ArcadeStageIndex + 2}" : "WINNER!",
                new Vector2(0, 255), 36, new Color(1f, 0.85f, 0.25f));

            if (flow.ArcadeScore > 0)
            {
                CreateBitmapTextNode(_menuRoot.transform, "ScoreLbl", $"SCORE {flow.ArcadeScore}", new Vector2(180, 175), 0.95f, new Color(1f, 0.92f, 0.35f));
            }

            var winPick = p1Won
                ? (flow.P1FighterPicks.Count > 0 ? flow.P1FighterPicks[0] : null)
                : (flow.P2FighterPicks.Count > 0 ? flow.P2FighterPicks[0] : null);
            if (winPick != null)
            {
                string faceFile = null;
                if (!winPick.Faces.TryGetValue("face_win", out faceFile))
                    winPick.Faces.TryGetValue("face_big", out faceFile);
                if (string.IsNullOrEmpty(faceFile))
                    winPick.Faces.TryGetValue("face", out faceFile);
                var sp = _loader.LoadFaceSprite("Fighters", winPick.Pack, faceFile);
                if (sp != null)
                {
                    var winPort = CreateHudBox(_menuRoot.transform, "WinnerPortrait", new Vector2(-360, -10), new Vector2(280, 300), Color.white);
                    winPort.sprite = sp;
                    winPort.preserveAspect = true;
                }
                var says = winPick.GetSays(flow.Profile.Language);
                string winName = winPick.GetDisplayName(flow.Profile.Language);
                string quote = (says != null && says.Count > 0) ? $"\"{says[0]}\"" : winName;
                CreateTextObj(_menuRoot.transform, "WinQuote", $"{winName}\n{quote}",
                    new Vector2(100, 105), new Vector2(680, 72), 22, Color.white, TextAnchor.MiddleCenter);
            }

            bool isFinalClear = !arcadeMore && p1Won && (GameModeUtil.IsArcade(flow.SelectedMode) || flow.SelectedMode == GameMode.MusouArcade);
            if (arcadeMore || isFinalClear)
            {
                CreateFlashMenuBtn(_menuRoot.transform, arcadeMore ? "NEXT STAGE" : "FINISH ARCADE", new Vector2(110, 10), new Vector2(320, 52), true, () =>
                {
                    _audio.PlayUiConfirm();
                    _root.ProceedAfterVictory();
                });
            }
            CreateFlashMenuBtn(_menuRoot.transform, "REMATCH", new Vector2(110, -58), new Vector2(300, 46), false, () =>
            {
                _audio.PlayUiConfirm();
                _root.StartBattleFromFlow();
            });
            CreateFlashMenuBtn(_menuRoot.transform, "SELECT CHAR", new Vector2(110, -120), new Vector2(300, 44), false, () =>
            {
                _audio.PlayUiBack();
                flow.StartModeSelection(flow.SelectedMode);
            });
            CreateFlashMenuBtn(_menuRoot.transform, "TITLE", new Vector2(110, -182), new Vector2(300, 44), false, () =>
            {
                _audio.PlayUiBack();
                _root.ExitBattleToMenu();
            });
        }

        private void BuildContinueScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "continue_bg.png", Color.white, new Color(0.06f, 0.04f, 0.08f, 1f));
            CreateBitmapTextNode(_menuRoot.transform, "Prompt", "CONTINUE?", new Vector2(0, 210), 1.5f, new Color(1f, 0.85f, 0.25f));
            _continueCountdownRoot = CreateBitmapTextNode(_menuRoot.transform, "Countdown", flow.ContinueCountdownSec.ToString(), new Vector2(0, 80), 2.2f, new Color(1f, 0.85f, 0.25f));
            if (flow.P1FighterPicks.Count > 0)
            {
                var p1 = flow.P1FighterPicks[0];
                var faceFile = p1.Faces.TryGetValue("face_big", out var fb) ? fb : (p1.Faces.TryGetValue("face", out var fn) ? fn : null);
                var sp = _loader.LoadFaceSprite("Fighters", p1.Pack, faceFile);
                if (sp != null)
                {
                    var img = CreateHudBox(_menuRoot.transform, "LoserFace", new Vector2(-340, -10), new Vector2(220, 240), new Color(0.65f, 0.65f, 0.72f, 1f));
                    img.sprite = sp; img.preserveAspect = true;
                }
            }
            CreateFlashMenuBtn(_menuRoot.transform, "YES", new Vector2(-120, -150), new Vector2(190, 48), true, () =>
            {
                _audio.PlayUiConfirm();
                _root.RetryFromContinue();
            });
            CreateFlashMenuBtn(_menuRoot.transform, "NO", new Vector2(120, -150), new Vector2(190, 48), false, () =>
            {
                _audio.PlayUiBack();
                flow.GoToGameOver();
            });
        }

        private void BuildGameOverScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "gameover_bg.png", Color.white, new Color(0.05f, 0.03f, 0.05f, 1f));
            CreateBitmapTextNode(_menuRoot.transform, "GoLbl", "GAME OVER", new Vector2(0, 140), 1.8f, new Color(1f, 0.28f, 0.24f));
            CreateBitmapTextNode(_menuRoot.transform, "ScoreLbl", $"SCORE {flow.ArcadeScore}", new Vector2(0, 20), 1.1f, Color.white);
            CreateFlashMenuBtn(_menuRoot.transform, "BACK TO TITLE", new Vector2(0, -170), new Vector2(280, 48), true, () =>
            {
                _audio.PlayUiConfirm();
                _root.ExitBattleToMenu();
            });
        }

        private void BuildCongratulateScreen(GameFlowController flow)
        {
            CreateBgSpritePanel(_menuRoot.transform, "Bg", "congratulations_bg.png", Color.white, new Color(0.08f, 0.08f, 0.14f, 1f));
            var winAllSp = _loader.LoadUiSprite("win_all_banner.png");
            if (winAllSp != null)
            {
                var wb = CreateHudBox(_menuRoot.transform, "WinAll", new Vector2(0, 60), new Vector2(720, 180), Color.white);
                wb.sprite = winAllSp; wb.preserveAspect = true;
            }
            CreateBitmapTextNode(_menuRoot.transform, "ScoreLbl", $"FINAL SCORE {flow.ArcadeScore}", new Vector2(0, -90), 1.15f, new Color(1f, 0.9f, 0.3f));
            CreateFlashMenuBtn(_menuRoot.transform, "BACK TO TITLE", new Vector2(0, -210), new Vector2(280, 48), true, () =>
            {
                _audio.PlayUiConfirm();
                _root.ExitBattleToMenu();
            });
        }

        private void BuildBattleHud()
        {
            for (int d = 0; d < 10; d++)
            {
                _timeDigits[d] = _loader.LoadUiSprite($"fight_time_num_{d}.png");
                _hitsDigits[d] = _loader.LoadUiSprite($"fight_hits_num_{d}.png");
            }
            for (int q = 0; q < 4; q++)
            {
                _qiDigits[q] = _loader.LoadUiSprite($"fight_qi_num_{q}.png");
                _qiFillSprites[q] = _loader.LoadUiSprite($"fight_qi_fill_{q + 1}.png");
            }
            _energyFillNormalSp = _loader.LoadUiSprite("fight_energy_fill.png");
            _energyFillOverloadSp = _loader.LoadUiSprite("fight_energy_fill_overload.png");
            _energyLabelBleachSp = _loader.LoadUiSprite("fight_energy_label_bleach.png");
            _energyLabelNarutoSp = _loader.LoadUiSprite("fight_energy_label_naruto.png");

            for (int r = 1; r <= 5; r++)
                _bannerSprites[$"round_{r}"] = _loader.LoadUiSprite($"fight_round_{r}.png");
            _bannerSprites["final"] = _loader.LoadUiSprite("fight_banner_final.png");
            _bannerSprites["ready"] = _loader.LoadUiSprite("fight_banner_ready.png");
            _bannerSprites["fight"] = _loader.LoadUiSprite("fight_banner_fight.png");
            _bannerSprites["ko"] = _loader.LoadUiSprite("fight_banner_ko.png");
            _bannerSprites["timeover"] = _loader.LoadUiSprite("fight_banner_timeover.png");
            _bannerSprites["draw"] = _loader.LoadUiSprite("fight_banner_draw.png");
            _bannerSprites["winner"] = _loader.LoadUiSprite("fight_banner_winner.png");
            _winOrbBleachSp = _loader.LoadUiSprite("fight_win_orb_bleach.png");
            _winOrbNarutoSp = _loader.LoadUiSprite("fight_win_orb_naruto.png");

            var hpFrameSp = _loader.LoadUiSprite("fight_hpbar.png");
            var hpFillSp = _loader.LoadUiSprite("fight_hp_fill.png");
            var hpRedSp = _loader.LoadUiSprite("fight_hp_red.png");
            var energyBgSp = _loader.LoadUiSprite("fight_energy_bg.png");
            var infSp = _loader.LoadUiSprite("fight_timer_inf.png");
            var orbSp = _loader.LoadUiSprite("fight_win_orb.png");
            var hitsLblSp = _loader.LoadUiSprite("fight_hits_label.png");

            // 1. Top-Center Official FightBar Frame (866x99 native pixels scaled uniformly at 1.24x)
            var topGo = new GameObject("TopHudFrame");
            topGo.transform.SetParent(_hudRoot.transform, false);
            var topRt = topGo.AddComponent<RectTransform>();
            topRt.anchorMin = topRt.anchorMax = new Vector2(0.5f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = new Vector2(0f, -4f);
            topRt.sizeDelta = new Vector2(866f, 99f);
            topRt.localScale = new Vector3(1.24f, 1.24f, 1f);

            // Subtle dark trough backing behind HP checkered cutouts
            CreatePixelImg(topRt, "P1HpBack", 138f, 30f, 254f, 15f, null, new Color(0.05f, 0.06f, 0.09f, 0.72f));
            CreatePixelImg(topRt, "P2HpBack", 474f, 29f, 254f, 15f, null, new Color(0.05f, 0.06f, 0.09f, 0.72f));

            if (hpFrameSp != null)
            {
                var frameImg = CreatePixelImg(topRt, "Frame", 0f, 0f, 866f, 99f, hpFrameSp, Color.white);
                frameImg.preserveAspect = true;
            }

            // P1 & P2 HP fills seated strictly inside the metallic troughs
            _p1HpTrail = CreatePixelFilledBar(topRt, "P1HpTrail", 138f, 30f, 254f, 15f, hpRedSp,
                hpRedSp != null ? Color.white : new Color(0.88f, 0.22f, 0.16f), Image.OriginHorizontal.Right);
            _p1HpFill = CreatePixelFilledBar(topRt, "P1Hp", 138f, 30f, 254f, 15f, hpFillSp,
                hpFillSp != null ? Color.white : new Color(0.22f, 0.85f, 0.35f), Image.OriginHorizontal.Right);

            _p2HpTrail = CreatePixelFilledBar(topRt, "P2HpTrail", 474f, 29f, 254f, 15f, hpRedSp,
                hpRedSp != null ? Color.white : new Color(0.88f, 0.22f, 0.16f), Image.OriginHorizontal.Left);
            _p2HpFill = CreatePixelFilledBar(topRt, "P2Hp", 474f, 29f, 254f, 15f, hpFillSp,
                hpFillSp != null ? Color.white : new Color(0.22f, 0.85f, 0.35f), Image.OriginHorizontal.Left);

            // Fighter Portraits nested inside left/right hex windows (P2 mirrored inward)
            _p1FaceImg = CreatePixelImg(topRt, "P1Face", 42f, 7f, 84f, 48f, null, new Color(0f, 0f, 0f, 0f));
            _p1FaceImg.preserveAspect = true;
            _p2FaceImg = CreatePixelImg(topRt, "P2Face", 740f, 7f, 84f, 48f, null, new Color(0f, 0f, 0f, 0f), mirrorX: true);
            _p2FaceImg.preserveAspect = true;

            // Center Timer Hexagon: show either infinite icon OR numeric countdown (never both overlapping)
            _timerInfImg = CreatePixelImg(topRt, "TimerInf", 413f, 26f, 43f, 27f, infSp, Color.white);
            _timerInfImg.preserveAspect = true;
            _timerInfImg.gameObject.SetActive(false);

            var timerDigitsImg = CreatePixelImg(topRt, "TimerDigits", 408.5f, 23.5f, 52f, 32f, null, Color.clear);
            _timerDigitsRoot = timerDigitsImg.transform;
            var timerTxtGo = new GameObject("TimerTxt");
            timerTxtGo.transform.SetParent(topRt, false);
            var ttRt = timerTxtGo.AddComponent<RectTransform>();
            SetPixelRect(ttRt, 404.5f, 21.5f, 60f, 36f);
            _timerTxt = timerTxtGo.AddComponent<Text>();
            _timerTxt.font = _font;
            _timerTxt.fontSize = 26;
            _timerTxt.color = Color.white;
            _timerTxt.alignment = TextAnchor.MiddleCenter;
            AddOutline(timerTxtGo, Color.black, 1.2f);

            // Energy Bars directly underneath HP troughs (matching Flash FightBar layout; upright labels!)
            CreatePixelImg(topRt, "P1EnergyBg", 254f, 49f, 140f, 10f, energyBgSp, energyBgSp != null ? Color.white : new Color(0.08f, 0.1f, 0.14f, 0.85f));
            _p1EnergyFill = CreatePixelFilledBar(topRt, "P1EnergyFill", 264f, 51.5f, 120f, 5f, _energyFillNormalSp,
                _energyFillNormalSp != null ? Color.white : new Color(0.25f, 0.85f, 1f), Image.OriginHorizontal.Right);
            _p1EnergyLabelImg = CreatePixelImg(topRt, "P1EnergyLbl", 192f, 48f, 58f, 12f, _energyLabelBleachSp, Color.white);
            _p1EnergyLabelImg.preserveAspect = true;

            CreatePixelImg(topRt, "P2EnergyBg", 472f, 49f, 140f, 10f, energyBgSp, energyBgSp != null ? Color.white : new Color(0.08f, 0.1f, 0.14f, 0.85f), mirrorX: true);
            _p2EnergyFill = CreatePixelFilledBar(topRt, "P2EnergyFill", 482f, 51.5f, 120f, 5f, _energyFillNormalSp,
                _energyFillNormalSp != null ? Color.white : new Color(0.25f, 0.85f, 1f), Image.OriginHorizontal.Right, mirrorX: true);
            _p2EnergyLabelImg = CreatePixelImg(topRt, "P2EnergyLbl", 616f, 48f, 58f, 12f, _energyLabelBleachSp, Color.white);
            _p2EnergyLabelImg.preserveAspect = true;

            // Win Orbs tucked neatly beneath the inner Energy bar ends
            _p1WinOrbs[0] = CreatePixelImg(topRt, "P1Orb_0", 368f, 63f, 18f, 24f, orbSp, new Color(0.3f, 0.3f, 0.35f, 0.45f));
            _p1WinOrbs[1] = CreatePixelImg(topRt, "P1Orb_1", 344f, 63f, 18f, 24f, orbSp, new Color(0.3f, 0.3f, 0.35f, 0.45f));
            _p2WinOrbs[0] = CreatePixelImg(topRt, "P2Orb_0", 480f, 63f, 18f, 24f, orbSp, new Color(0.3f, 0.3f, 0.35f, 0.45f));
            _p2WinOrbs[1] = CreatePixelImg(topRt, "P2Orb_1", 504f, 63f, 18f, 24f, orbSp, new Color(0.3f, 0.3f, 0.35f, 0.45f));
            foreach (var o in _p1WinOrbs) if (o != null) o.preserveAspect = true;
            foreach (var o in _p2WinOrbs) if (o != null) o.preserveAspect = true;

            // Fighter Names + Wins fallback cleanly positioned beside inner bottom edges
            _p1NameTxt = CreatePixelText(topRt, "P1Name", "P1", 140f, 63f, 198f, 22f, 14, Color.white, TextAnchor.MiddleLeft);
            _p2NameTxt = CreatePixelText(topRt, "P2Name", "P2", 528f, 63f, 198f, 22f, 14, Color.white, TextAnchor.MiddleRight);
            _p1WinsTxt = CreatePixelText(topRt, "P1Wins", "", 305f, 63f, 36f, 22f, 14, new Color(1f, 0.85f, 0.2f), TextAnchor.MiddleRight);
            _p2WinsTxt = CreatePixelText(topRt, "P2Wins", "", 525f, 63f, 36f, 22f, 14, new Color(1f, 0.85f, 0.2f), TextAnchor.MiddleLeft);

            // Compact Pause button centered directly beneath the timer hex
            var pauseGo = new GameObject("Btn_Pause");
            pauseGo.transform.SetParent(topRt, false);
            var pauseRt = pauseGo.AddComponent<RectTransform>();
            SetPixelRect(pauseRt, 403f, 66f, 60f, 40f);
            var pauseImg = pauseGo.AddComponent<Image>();
            pauseImg.color = new Color(0.08f, 0.12f, 0.18f, 0.82f);
            AddOutline(pauseGo, new Color(0.24f, 0.82f, 0.96f, 0.65f), 1f);
            var pauseBtn = pauseGo.AddComponent<Button>();
            pauseBtn.targetGraphic = pauseImg;
            pauseBtn.onClick.AddListener(TogglePause);
            CreateTextObj(pauseGo.transform, "Txt", "II", Vector2.zero, new Vector2(60f, 40f), 17, Color.white, TextAnchor.MiddleCenter);

            // 2. Combo Counters (Top-Left / Top-Right below portraits, displaying both digits AND official HITS label)
            BuildComboCorner(true, hitsLblSp, out _p1ComboDigitsRoot, out _p1HitsLabelImg, out _p1ComboTxt);
            BuildComboCorner(false, hitsLblSp, out _p2ComboDigitsRoot, out _p2HitsLabelImg, out _p2ComboTxt);

            // 3. Official Center Round / KO / Winner Banner
            _bannerImg = CreateHudBox(_hudRoot.transform, "BannerImg", new Vector2(0, 58), new Vector2(460, 130), Color.white);
            _bannerImg.preserveAspect = true;
            _bannerImg.gameObject.SetActive(false);
            _bannerTxt = CreateTextObj(_hudRoot.transform, "Banner", "", new Vector2(0, 45), new Vector2(900, 90), 50, new Color(1f, 0.85f, 0.2f), TextAnchor.MiddleCenter).GetComponent<Text>();
            AddOutline(_bannerTxt.gameObject, Color.black, 2f);

            // 4. Bottom-Left & Bottom-Right Official Qi + Assist Corners (clean upright READY + 0..3 digits)
            BuildQiCorner(true);
            BuildQiCorner(false);

            // 5. Training labels
            _trainingTxt = CreateTextObj(_hudRoot.transform, "TrainingInfo", "", new Vector2(0, 212), new Vector2(680, 28), 15, new Color(0.7f, 1f, 0.8f), TextAnchor.MiddleCenter).GetComponent<Text>();
            AddOutline(_trainingTxt.gameObject, Color.black, 1.2f);
            _inputHistoryTxt = CreateTextObj(_hudRoot.transform, "InputHist", "", new Vector2(-530, -10), new Vector2(160, 240), 16, new Color(1f, 0.95f, 0.7f), TextAnchor.UpperLeft).GetComponent<Text>();
            AddOutline(_inputHistoryTxt.gameObject, Color.black, 1.2f);
        }

        private void BuildComboCorner(bool isP1, Sprite hitsLblSp, out Transform digitsRoot, out Image labelImg, out Text fallbackTxt)
        {
            var go = new GameObject(isP1 ? "P1ComboRoot" : "P2ComboRoot");
            go.transform.SetParent(_hudRoot.transform, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = isP1 ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rt.pivot = isP1 ? new Vector2(0f, 0.5f) : new Vector2(1f, 0.5f);
            rt.anchoredPosition = isP1 ? new Vector2(26f, -150f) : new Vector2(-26f, -150f);
            rt.sizeDelta = new Vector2(220f, 48f);

            var digitsBox = CreateHudBox(rt, "Digits", new Vector2(-42f, 0f), new Vector2(110f, 46f), Color.clear);
            digitsRoot = digitsBox.transform;

            labelImg = CreateHudBox(rt, "HitsLbl", new Vector2(54f, -4f), new Vector2(74f, 38f), Color.white);
            labelImg.sprite = hitsLblSp;
            labelImg.preserveAspect = true;
            labelImg.gameObject.SetActive(false);

            fallbackTxt = CreateTextObj(rt, "Txt", "", Vector2.zero, new Vector2(220f, 44f), 26, new Color(1f, 0.7f, 0.15f), TextAnchor.MiddleCenter).GetComponent<Text>();
            AddOutline(fallbackTxt.gameObject, Color.black, 1.5f);
        }

        private void BuildQiCorner(bool isP1)
        {
            var barFrameSp = _loader.LoadUiSprite("fight_qbar_barframe.png");
            var fzFrameSp = _loader.LoadUiSprite("fight_qbar_fzframe.png");
            var faceFrameSp = _loader.LoadUiSprite("fight_qbar_faceframe.png");
            var fzRingSp = _loader.LoadUiSprite("fight_qbar_fzring.png");
            var readySp = _loader.LoadUiSprite("fight_qbar_ready.png");

            var cornerGo = new GameObject(isP1 ? "P1QiRoot" : "P2QiRoot");
            cornerGo.transform.SetParent(_hudRoot.transform, false);
            var cornerRt = cornerGo.AddComponent<RectTransform>();
            cornerRt.anchorMin = cornerRt.anchorMax = isP1 ? Vector2.zero : new Vector2(1f, 0f);
            cornerRt.pivot = isP1 ? Vector2.zero : new Vector2(1f, 0f);
            cornerRt.anchoredPosition = isP1 ? new Vector2(22f, 16f) : new Vector2(-22f, 16f);
            cornerRt.sizeDelta = new Vector2(242f, 51f);
            cornerRt.localScale = new Vector3(1.32f, 1.32f, 1f);

            float barFrameX = isP1 ? 51f : 0f;
            float troughX = isP1 ? 61f : 56f;
            float digitX = isP1 ? 200f : 26f;
            float hexX = isP1 ? 0f : 176f;
            var originH = Image.OriginHorizontal.Left; // mirrorX already flips local Left -> Right for P2

            CreatePixelImg(cornerRt, "QBarBack", troughX, 33f, 125f, 10f, null, new Color(0.05f, 0.07f, 0.10f, 0.78f));
            CreatePixelImg(cornerRt, "QBarFrame", barFrameX, 26f, 191f, 23f, barFrameSp, barFrameSp != null ? Color.white : new Color(0.15f, 0.25f, 0.35f, 0.9f), mirrorX: !isP1);

            var qiBase = CreatePixelFilledBar(cornerRt, "QiBaseFill", troughX, 33f, 125f, 10f, _qiFillSprites[0], Color.white, originH, mirrorX: !isP1);
            qiBase.gameObject.SetActive(false);
            var qiFill = CreatePixelFilledBar(cornerRt, "QiFill", troughX, 33f, 125f, 10f, _qiFillSprites[0], _qiFillSprites[0] != null ? Color.white : new Color(0.2f, 0.8f, 1f), originH, mirrorX: !isP1);

            var qiDigit = CreatePixelImg(cornerRt, "QiDigit", digitX, 30.5f, 16f, 14f, _qiDigits[0], _qiDigits[0] != null ? Color.white : Color.clear);
            qiDigit.preserveAspect = true;

            CreatePixelImg(cornerRt, "FzHexBg", hexX, 4f, 66f, 47f, fzFrameSp, fzFrameSp != null ? Color.white : new Color(0.1f, 0.14f, 0.2f, 0.9f));

            var ringImg = CreatePixelImg(cornerRt, "FzRing", hexX + 1f, 5f, 64f, 45f, fzRingSp, fzRingSp != null ? Color.white : new Color(1f, 0.65f, 0.2f));
            ringImg.type = Image.Type.Filled;
            ringImg.fillMethod = Image.FillMethod.Vertical;
            ringImg.fillOrigin = (int)Image.OriginVertical.Bottom;
            ringImg.fillAmount = 1f;

            CreatePixelImg(cornerRt, "FzFaceFrame", hexX + 5.5f, 8f, 55f, 39f, faceFrameSp, faceFrameSp != null ? Color.white : new Color(0.08f, 0.08f, 0.12f, 0.95f));

            var astFace = CreatePixelImg(cornerRt, "AssistFace", hexX + 12f, 11f, 42f, 33f, null, Color.clear, mirrorX: !isP1);
            astFace.preserveAspect = true;

            var readyImg = CreatePixelImg(cornerRt, "ReadyBadge", hexX + 16.5f, 0f, 33f, 12f, readySp, Color.white);
            readyImg.preserveAspect = true;
            readyImg.gameObject.SetActive(false);

            if (isP1)
            {
                _p1QiBaseFill = qiBase;
                _p1QiFill = qiFill;
                _p1QiDigitImg = qiDigit;
                _p1AssistFaceImg = astFace;
                _p1AssistReadyImg = readyImg;
            }
            else
            {
                _p2QiBaseFill = qiBase;
                _p2QiFill = qiFill;
                _p2QiDigitImg = qiDigit;
                _p2AssistFaceImg = astFace;
                _p2AssistReadyImg = readyImg;
            }
        }

        private Image _p1FzRing => _p1AssistFaceImg != null ? _p1AssistFaceImg.transform.parent.Find("FzRing")?.GetComponent<Image>() : null;
        private Image _p2FzRing => _p2AssistFaceImg != null ? _p2AssistFaceImg.transform.parent.Find("FzRing")?.GetComponent<Image>() : null;

        private void UpdateBattleHud(MatchEngine engine)
        {
            if (engine.P1 != null)
            {
                _p1HpFill.fillAmount = Mathf.Clamp01(engine.P1.Hp / Mathf.Max(1f, engine.P1.HpMax));
                _p1HpTrail.fillAmount = Mathf.Clamp01(engine.P1.HpRedTrail / Mathf.Max(1f, engine.P1.HpMax));
                UpdateEnergyBar(_p1EnergyFill, _p1EnergyLabelImg, engine.P1);
                UpdateQiCorner(_p1QiBaseFill, _p1QiFill, _p1QiDigitImg, _p1FzRing, _p1AssistReadyImg, _p1AssistFaceImg, engine.P1);
                _p1NameTxt.text = _root.Flow.Catalog.FighterById.TryGetValue(engine.P1.VariantId, out var c1)
                    ? c1.GetDisplayName(_root.Flow.Profile.Language) : engine.P1.VariantId;
                _p1WinsTxt.text = _p1WinOrbs[0]?.sprite == null && engine.P1Wins > 0 ? new string('*', engine.P1Wins) : "";
                UpdateWinOrbs(_p1WinOrbs, engine.P1Wins, engine.P1WinComicTypes);
                int p1Hits = engine.P2 != null ? engine.P2.ComboCount : 0;
                RenderComboCounter(_p1ComboDigitsRoot, _p1HitsLabelImg, _p1ComboTxt, p1Hits);
                ApplyHudPortrait(_p1FaceImg, engine.P1);
            }
            if (engine.P2 != null)
            {
                _p2HpFill.fillAmount = Mathf.Clamp01(engine.P2.Hp / Mathf.Max(1f, engine.P2.HpMax));
                _p2HpTrail.fillAmount = Mathf.Clamp01(engine.P2.HpRedTrail / Mathf.Max(1f, engine.P2.HpMax));
                UpdateEnergyBar(_p2EnergyFill, _p2EnergyLabelImg, engine.P2);
                UpdateQiCorner(_p2QiBaseFill, _p2QiFill, _p2QiDigitImg, _p2FzRing, _p2AssistReadyImg, _p2AssistFaceImg, engine.P2);
                _p2NameTxt.text = _root.Flow.Catalog.FighterById.TryGetValue(engine.P2.VariantId, out var c2)
                    ? c2.GetDisplayName(_root.Flow.Profile.Language) : engine.P2.VariantId;
                _p2WinsTxt.text = _p2WinOrbs[0]?.sprite == null && engine.P2Wins > 0 ? new string('*', engine.P2Wins) : "";
                UpdateWinOrbs(_p2WinOrbs, engine.P2Wins, engine.P2WinComicTypes);
                int p2Hits = engine.P1 != null ? engine.P1.ComboCount : 0;
                RenderComboCounter(_p2ComboDigitsRoot, _p2HitsLabelImg, _p2ComboTxt, p2Hits);
                ApplyHudPortrait(_p2FaceImg, engine.P2);
            }

            if (engine.TimeRemainingSec < 0)
            {
                HideSpriteDigits(_timerDigitsRoot);
                if (_timerInfImg != null && _timerInfImg.sprite != null)
                {
                    _timerInfImg.gameObject.SetActive(true);
                    _timerTxt.text = "";
                }
                else
                {
                    if (_timerInfImg != null) _timerInfImg.gameObject.SetActive(false);
                    _timerTxt.text = "∞";
                }
            }
            else if (_timeDigits[0] != null)
            {
                if (_timerInfImg != null) _timerInfImg.gameObject.SetActive(false);
                _timerTxt.text = "";
                RenderSpriteDigits(_timerDigitsRoot, engine.TimeRemainingSec.ToString("D2"), _timeDigits, 19f, 26f);
            }
            else
            {
                if (_timerInfImg != null) _timerInfImg.gameObject.SetActive(false);
                HideSpriteDigits(_timerDigitsRoot);
                _timerTxt.text = engine.TimeRemainingSec.ToString("D2");
            }

            UpdateBannerVisual(engine.BannerMessage, engine.BannerCode);

            if (engine.Setup.Mode == GameMode.Training)
            {
                _trainingTxt.text = $"[F1] Dummy: {engine.TrainingMode}   |   [F2] Hitboxes: {(engine.ShowHitboxesOverlay ? "ON" : "OFF")}   |   [F5] Reset";
                _inputHistoryTxt.text = string.Join("\n", engine.InputHistory);
            }
            else
            {
                _trainingTxt.text = "";
                _inputHistoryTxt.text = "";
            }
        }

        private void UpdateEnergyBar(Image fill, Image labelImg, FighterEntity fighter)
        {
            if (fill == null) return;
            float frac = Mathf.Clamp01(fighter.Energy / BvnConfig.EnergyMax);
            fill.fillAmount = frac;
            bool warn = fighter.EnergyOverLoad || frac < 0.30f;
            if (warn)
            {
                bool redPhase = fighter.EnergyOverLoad || ((Time.frameCount / 6) % 2 == 0);
                Sprite s = (redPhase && _energyFillOverloadSp != null) ? _energyFillOverloadSp : _energyFillNormalSp;
                if (s != null) fill.sprite = s;
                fill.color = s != null ? Color.white : (redPhase ? new Color(1f, 0.2f, 0.25f) : new Color(0.25f, 0.85f, 1f));
            }
            else
            {
                if (_energyFillNormalSp != null) fill.sprite = _energyFillNormalSp;
                fill.color = _energyFillNormalSp != null ? Color.white : new Color(0.25f, 0.85f, 1f);
            }
            if (labelImg != null)
            {
                bool isNaruto = fighter.Variant != null && fighter.Variant.ComicType == 1;
                Sprite lSp = isNaruto ? _energyLabelNarutoSp : _energyLabelBleachSp;
                labelImg.sprite = lSp;
                labelImg.color = lSp != null ? Color.white : Color.clear;
            }
        }

        private void UpdateQiCorner(Image baseFill, Image fill, Image digitImg, Image fzRing, Image readyImg, Image assistFace, FighterEntity fighter)
        {
            float qiNorm = BvnConfig.ClampF(fighter.Qi / 100f, 0f, 3f);
            int tier = Math.Min(3, (int)qiNorm);
            if (baseFill != null)
            {
                if (tier >= 1 && _qiFillSprites[tier - 1] != null)
                {
                    baseFill.gameObject.SetActive(true);
                    baseFill.sprite = tier >= 3 && _qiFillSprites[3] != null ? _qiFillSprites[3] : _qiFillSprites[tier - 1];
                    baseFill.color = Color.white;
                    baseFill.fillAmount = 1f;
                }
                else
                {
                    baseFill.gameObject.SetActive(false);
                }
            }
            if (fill != null)
            {
                Sprite tierSp = _qiFillSprites[tier] ?? _qiFillSprites[0];
                if (tierSp != null)
                {
                    fill.sprite = tierSp;
                    fill.color = Color.white;
                }
                else
                {
                    fill.color = tier >= 3 ? new Color(1f, 0.25f, 0.22f) : (tier >= 1 ? new Color(1f, 0.82f, 0.2f) : new Color(0.2f, 0.78f, 1f));
                }
                fill.fillAmount = tier >= 3 ? 1f : Mathf.Clamp01(qiNorm - tier);
            }
            if (digitImg != null)
            {
                Sprite dSp = _qiDigits[tier];
                digitImg.sprite = dSp;
                digitImg.color = dSp != null ? Color.white : Color.clear;
            }
            float fzFrac = Mathf.Clamp01(fighter.FzQi / BvnConfig.FzQiMax);
            if (fzRing != null)
                fzRing.fillAmount = fzFrac;
            if (readyImg != null)
                readyImg.gameObject.SetActive(fzFrac >= 0.999f && readyImg.sprite != null);
            ApplyAssistPortrait(assistFace, fighter);
        }

        private void UpdateWinOrbs(Image[] orbs, int wins, List<int> comicTypes)
        {
            for (int i = 0; i < orbs.Length; i++)
            {
                if (orbs[i] == null) continue;
                if (i < wins)
                {
                    int ct = (comicTypes != null && i < comicTypes.Count) ? comicTypes[i] : 0;
                    Sprite sp = ct == 1 ? (_winOrbNarutoSp ?? _winOrbBleachSp) : (_winOrbBleachSp ?? _winOrbNarutoSp);
                    if (sp != null) orbs[i].sprite = sp;
                    orbs[i].color = Color.white;
                }
                else
                {
                    orbs[i].color = new Color(0.25f, 0.28f, 0.34f, 0.45f);
                }
            }
        }

        private void RenderComboCounter(Transform digitsRoot, Image labelImg, Text fallbackTxt, int hits)
        {
            if (hits < 2)
            {
                fallbackTxt.text = "";
                HideSpriteDigits(digitsRoot);
                if (labelImg != null) labelImg.gameObject.SetActive(false);
                return;
            }
            if (_hitsDigits[0] != null)
            {
                RenderSpriteDigits(digitsRoot, hits.ToString(), _hitsDigits, 32f, 42f);
                if (labelImg != null && labelImg.sprite != null)
                {
                    labelImg.gameObject.SetActive(true);
                    fallbackTxt.text = "";
                }
                else
                {
                    if (labelImg != null) labelImg.gameObject.SetActive(false);
                    fallbackTxt.text = "      HITS!";
                }
            }
            else
            {
                if (labelImg != null) labelImg.gameObject.SetActive(false);
                fallbackTxt.text = $"{hits} HITS!";
            }
        }

        private void UpdateBannerVisual(string msg, string code)
        {
            if (string.IsNullOrEmpty(msg))
            {
                _bannerImg.gameObject.SetActive(false);
                _bannerTxt.text = "";
                return;
            }
            string key = code;
            if (string.IsNullOrEmpty(key))
            {
                if (msg.IndexOf("READY", StringComparison.OrdinalIgnoreCase) >= 0) key = "ready";
                else if (msg.IndexOf("FIGHT", StringComparison.OrdinalIgnoreCase) >= 0) key = "fight";
                else if (msg.IndexOf("DRAW", StringComparison.OrdinalIgnoreCase) >= 0) key = "draw";
                else if (msg.IndexOf("TIME OVER", StringComparison.OrdinalIgnoreCase) >= 0) key = "timeover";
                else if (msg.IndexOf("K.O.", StringComparison.OrdinalIgnoreCase) >= 0) key = "ko";
                else if (msg.IndexOf("VICTORY", StringComparison.OrdinalIgnoreCase) >= 0) key = "winner";
            }

            if (key != null && _bannerSprites.TryGetValue(key, out var sp) && sp != null)
            {
                _bannerImg.sprite = sp;
                _bannerImg.gameObject.SetActive(true);
                _bannerTxt.text = "";
            }
            else
            {
                _bannerImg.gameObject.SetActive(false);
                _bannerTxt.text = msg;
            }
        }

        private static void RenderSpriteDigits(Transform root, string digits, Sprite[] table, float w, float h)
        {
            if (root == null || string.IsNullOrEmpty(digits)) return;
            float totalW = digits.Length * w;
            float startX = -totalW * 0.5f + w * 0.5f;
            for (int i = 0; i < digits.Length; i++)
            {
                char ch = digits[i];
                int d = ch - '0';
                Sprite sp = (d >= 0 && d <= 9) ? table[d] : null;
                Image img;
                if (i < root.childCount)
                {
                    var go = root.GetChild(i).gameObject;
                    go.SetActive(true);
                    img = go.GetComponent<Image>();
                }
                else
                {
                    var go = new GameObject($"Digit_{i}");
                    go.transform.SetParent(root, false);
                    img = go.AddComponent<Image>();
                }
                img.rectTransform.anchoredPosition = new Vector2(startX + i * w, 0f);
                img.rectTransform.sizeDelta = new Vector2(w, h);
                img.sprite = sp;
                img.color = sp != null ? Color.white : Color.clear;
                img.preserveAspect = true;
            }
            for (int i = digits.Length; i < root.childCount; i++)
                root.GetChild(i).gameObject.SetActive(false);
        }

        private static void HideSpriteDigits(Transform root)
        {
            if (root == null) return;
            for (int i = 0; i < root.childCount; i++)
                root.GetChild(i).gameObject.SetActive(false);
        }

        private GameObject CreateBgSpritePanel(Transform parent, string name, string uiPath, Color spriteTint, Color fallbackTint)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            var sp = _loader.LoadUiSprite(uiPath);
            if (sp != null)
            {
                img.sprite = sp;
                img.color = spriteTint;
            }
            else
            {
                img.color = fallbackTint;
            }
            return go;
        }

        private void ApplyHudPortrait(Image img, FighterEntity fighter)
        {
            if (img == null || fighter == null) return;
            Sprite sp = null;
            if (_root.Flow.Catalog.FighterById.TryGetValue(fighter.VariantId, out var catEntry))
            {
                if (catEntry.Faces.TryGetValue("face_bar", out var barFile) || catEntry.Faces.TryGetValue("face", out barFile))
                    sp = _loader.LoadFaceSprite("Fighters", fighter.PackId, barFile);
            }
            img.sprite = sp;
            img.color = sp != null ? Color.white : Color.clear;
            img.preserveAspect = true;
        }

        private void ApplyAssistPortrait(Image img, FighterEntity fighter)
        {
            if (img == null || fighter == null) return;
            Sprite sp = null;
            var ast = fighter.AssistCatalog;
            if (ast != null && (ast.Faces.TryGetValue("face", out var faceFile) || ast.Faces.TryGetValue("face_bar", out faceFile)))
                sp = _loader.LoadFaceSprite("Assists", ast.Pack, faceFile);
            if (sp != null)
            {
                img.sprite = sp;
                img.color = Color.white;
                img.preserveAspect = true;
            }
            else
            {
                img.sprite = null;
                img.color = Color.clear;
            }
        }

        private static void SetPixelRect(RectTransform rt, float x, float yFromTop, float w, float h, bool mirrorX = false)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + w * 0.5f, -(yFromTop + h * 0.5f));
            if (mirrorX) rt.localScale = new Vector3(-1f, 1f, 1f);
        }

        private static Image CreatePixelImg(Transform parent, string name, float x, float yFromTop, float w, float h, Sprite sp, Color c, bool mirrorX = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            SetPixelRect(rt, x, yFromTop, w, h, mirrorX);
            var im = go.AddComponent<Image>();
            im.sprite = sp;
            im.color = c;
            return im;
        }

        private static Image CreatePixelFilledBar(Transform parent, string name, float x, float yFromTop, float w, float h, Sprite sp, Color c, Image.OriginHorizontal origin, bool mirrorX = false)
        {
            var im = CreatePixelImg(parent, name, x, yFromTop, w, h, sp, c, mirrorX);
            im.type = Image.Type.Filled;
            im.fillMethod = Image.FillMethod.Horizontal;
            im.fillOrigin = (int)origin;
            im.fillAmount = 1f;
            return im;
        }

        private Text CreatePixelText(Transform parent, string name, string text, float x, float yFromTop, float w, float h, int fontSize, Color c, TextAnchor align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            SetPixelRect(rt, x, yFromTop, w, h);
            var t = go.AddComponent<Text>();
            t.raycastTarget = false;
            t.font = _font;
            t.text = text;
            t.fontSize = fontSize;
            t.color = c;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            AddOutline(go, new Color(0f, 0f, 0f, 0.92f), 1.1f);
            return t;
        }

        private static void AddOutline(GameObject go, Color c, float dist = 1.2f)
        {
            var ol = go.AddComponent<Outline>();
            ol.effectColor = c;
            ol.effectDistance = new Vector2(dist, -dist);
        }

        private void BuildPauseOverlay()
        {
            CreateBannerText(_pauseRoot.transform, "PAUSED", new Vector2(0, 175), 42, new Color(1f, 0.85f, 0.25f));
            CreateMenuBtn(_pauseRoot.transform, "RESUME FIGHT", new Vector2(0, 95), new Vector2(280, 46), new Color(0.16f, 0.48f, 0.30f), () => SetPaused(false));
            CreateMenuBtn(_pauseRoot.transform, "MOVE LIST", new Vector2(0, 35), new Vector2(280, 46), new Color(0.24f, 0.34f, 0.56f), () =>
            {
                _pauseMoveListOpen = !_pauseMoveListOpen;
                if (_pauseMoveListObj != null) _pauseMoveListObj.SetActive(_pauseMoveListOpen);
            });
            CreateMenuBtn(_pauseRoot.transform, "RESTART MATCH", new Vector2(0, -25), new Vector2(280, 46), new Color(0.18f, 0.38f, 0.64f), () => { SetPaused(false); _root.StartBattleFromFlow(); });
            CreateMenuBtn(_pauseRoot.transform, "EXIT TO MENU", new Vector2(0, -85), new Vector2(280, 46), new Color(0.62f, 0.18f, 0.16f), () => { SetPaused(false); _root.ExitBattleToMenu(); });

            _pauseMoveListObj = CreatePanel(_pauseRoot.transform, "PauseMoveList", new Color(0f, 0f, 0f, 0.90f));
            var mvSp = _loader.LoadUiSprite("movelist.jpg");
            if (mvSp != null)
            {
                var mvImg = CreateHudBox(_pauseMoveListObj.transform, "MoveArt", new Vector2(0, 20), new Vector2(860, 460), Color.white);
                mvImg.sprite = mvSp; mvImg.preserveAspect = true;
            }
            CreateMenuBtn(_pauseMoveListObj.transform, "CLOSE MOVE LIST", new Vector2(0, -260), new Vector2(240, 44), new Color(0.65f, 0.18f, 0.16f), () =>
            {
                _pauseMoveListOpen = false;
                _pauseMoveListObj.SetActive(false);
            });
            _pauseMoveListObj.SetActive(false);

            _trainingControls = CreatePanel(_pauseRoot.transform, "TrainingControls", Color.clear);
            var buttons = _trainingControls.transform;
            var size = new Vector2(220, 50);
            var color = new Color(0.12f, 0.28f, 0.42f);
            CreateMenuBtn(buttons, "CYCLE DUMMY", new Vector2(-240, -190), size, color, () => _root.Engine.CycleTrainingDummyMode());
            CreateMenuBtn(buttons, "TOGGLE HITBOXES", new Vector2(0, -190), size, color, () => _root.Engine.ShowHitboxesOverlay = !_root.Engine.ShowHitboxesOverlay);
            CreateMenuBtn(buttons, "RESET POSITIONS", new Vector2(240, -190), size, color, () => _root.Engine.ResetTrainingPositions());
        }

        private void BuildTouchPad()
        {
            var drv = _root.InputDriver;
            // Left D-Pad
            AddTouchBtn("Left", "◀", 68, 221, v => drv.TouchLeft = v);
            AddTouchBtn("Right", "▶", 256, 221, v => drv.TouchRight = v);
            AddTouchBtn("Up", "▲", 162, 315, v => drv.TouchUp = v);
            AddTouchBtn("Down", "▼", 162, 127, v => drv.TouchDown = v);
            AddTouchBtn("Atk", "ATK", 264, 156, v => drv.TouchAttack = v);
            AddTouchBtn("Jmp", "JUMP", 166, 122, v => drv.TouchJump = v);
            AddTouchBtn("Dash", "DASH", 68, 156, v => drv.TouchDash = v);
            AddTouchBtn("Skill", "SKILL", 264, 254, v => drv.TouchSkill = v);
            AddTouchBtn("Bisha", "ULT", 166, 220, v => drv.TouchSuper = v);
            AddTouchBtn("Assist", "ASSIST", 68, 254, v => drv.TouchAssist = v);
            AddTouchBtn("Wankai", "FORM", 166, 318, v => drv.TouchWankai = v);
        }

        private void AddTouchBtn(string name, string label, float inset, float y, Action<bool> setter)
        {
            bool right = _pad.Count >= 4;
            var size = new Vector2(90, 90);
            var img = CreateHudBox(_touchRoot.transform, $"Touch_{name}", Vector2.zero, size, Color.clear);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(right ? 1 : 0, 0);
            rt.anchoredPosition = new Vector2(right ? -inset : inset, y);
            img.raycastTarget = false;
            CreateTextObj(rt, "Txt", label, Vector2.zero, size, right ? 20 : 30, Color.white, TextAnchor.MiddleCenter);
            _pad.Add((img, setter));
        }

        // Resolve every active contact each render frame so sliding, cancellation and
        // multiple fingers on one control do not depend on the order of pointer exits.
        public void SampleTouchPad()
        {
            if (!_touchRoot.activeInHierarchy) return;
            int count = Input.touchCount;
            foreach (var pad in _pad)
            {
                var rt = pad.image.rectTransform;
                bool pressed = count == 0 && Input.GetMouseButton(0) &&
                               RectTransformUtility.RectangleContainsScreenPoint(rt, Input.mousePosition);
                for (int i = 0; i < count && !pressed; i++)
                {
                    Touch t = Input.GetTouch(i);
                    pressed = t.phase != TouchPhase.Canceled && t.phase != TouchPhase.Ended &&
                              RectTransformUtility.RectangleContainsScreenPoint(rt, t.position);
                }
                pad.set(pressed);
                pad.image.color = pressed ? new Color(0.08f, 0.56f, 0.82f, 0.83f) : new Color(0.05f, 0.10f, 0.17f, 0.54f);
            }
        }

        private GameObject CreatePanel(Transform parent, string name, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            if (c.a > 0f)
            {
                var img = go.AddComponent<Image>();
                img.color = c;
            }
            return go;
        }

        private Image CreateHudBox(Transform parent, string name, Vector2 pos, Vector2 size, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var im = go.AddComponent<Image>();
            im.color = c;
            return im;
        }

        private GameObject CreateTextObj(Transform parent, string name, string text, Vector2 pos, Vector2 size, int fontSize, Color c, TextAnchor align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var t = go.AddComponent<Text>();
            t.raycastTarget = false;
            t.font = _font;
            t.text = text;
            t.fontSize = fontSize;
            t.color = c;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return go;
        }

        private void CreateBannerText(Transform parent, string text, Vector2 pos, int fontSize, Color c)
        {
            var go = CreateTextObj(parent, "Lbl_" + text, text, pos, new Vector2(1050, fontSize + 24), fontSize, c, TextAnchor.MiddleCenter);
            AddOutline(go, new Color(0f, 0f, 0f, 0.85f), 1.2f);
        }

        private Button CreateMenuBtn(Transform parent, string label, Vector2 pos, Vector2 size, Color bgColor, Action onClick, Color? borderColor = null)
        {
            var go = new GameObject("Btn_" + (string.IsNullOrEmpty(label) ? "Card" : label));
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.color = bgColor;
            AddOutline(go, borderColor ?? new Color(0.24f, 0.78f, 0.94f, 0.55f), 1.5f);
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());
            if (!string.IsNullOrEmpty(label))
            {
                var txtGo = CreateTextObj(go.transform, "Txt", label, Vector2.zero, size - new Vector2(12, 8), 18, Color.white, TextAnchor.MiddleCenter);
                AddOutline(txtGo, new Color(0f, 0f, 0f, 0.85f), 1f);
            }
            return btn;
        }

        private static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(parent.GetChild(i).gameObject);
        }
    }
}
