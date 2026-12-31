using System;
using System.Collections.Generic;

namespace Bvn.Core
{
    public enum GameScreen
    {
        Title = 0,
        ModeSelect = 1,
        Select = 2,
        Battle = 3,
        Victory = 4,
        Settings = 5,
        MoveList = 6,
        Credits = 7,
        Logo = 8,
        Loading = 9,
        Continue = 10,
        GameOver = 11,
        Congratulate = 12,
        HowToPlay = 13
    }

    public enum SelectStep
    {
        P1Fighter = 0,
        P1Assist = 1,
        P2Fighter = 2,
        P2Assist = 3,
        Map = 4,
        Ready = 5
    }

    /// <summary>
    /// High-level state machine coordinating Title -> Mode -> Character/Assist/Map Select ->
    /// Battle (VS / Arcade / Training / Musou) -> Victory/Next Stage -> Settings.
    /// </summary>
    public sealed class GameFlowController
    {
        public GameScreen Screen { get; private set; } = GameScreen.Title;
        public SelectStep SelectStage { get; private set; } = SelectStep.P1Fighter;
        public GameMode SelectedMode = GameMode.SingleVsCpu;

        public CatalogData Catalog { get; }
        public SaveProfile Profile { get; }
        public Dictionary<string, string> LocalizedUi { get; }
        public MissionCatalogData Missions { get; }
        public List<MusouMissionData> MusouMissions { get; }

        public List<CatalogVariantEntry> P1FighterPicks = new List<CatalogVariantEntry>();
        public CatalogVariantEntry P1AssistPick;
        public List<CatalogVariantEntry> P2FighterPicks = new List<CatalogVariantEntry>();
        public CatalogVariantEntry P2AssistPick;
        public CatalogMapEntry SelectedMap;

        public int ArcadeStageIndex;
        public int ArcadeScore;
        public int ContinueCountdownSec = 9;
        public bool CanContinue { get; private set; }
        public int LastWinnerTeam { get; private set; }
        private readonly System.Random _rng = new System.Random();
        private bool _stageScored;
        private bool IsCampaign => GameModeUtil.IsArcade(SelectedMode) || SelectedMode == GameMode.MusouArcade;
        public float CurrentEnemyAttackRate = 1f;
        public float CurrentEnemyHpRate = 1f;
        public MusouMissionData CurrentMusouMission;
        public string StatusToast;

        public GameFlowController(
            CatalogData catalog,
            SaveProfile profile,
            Dictionary<string, string> localizedUi = null,
            MissionCatalogData missions = null,
            List<MusouMissionData> musouMissions = null)
        {
            Catalog = catalog ?? new CatalogData();
            Profile = profile ?? new SaveProfile();
            LocalizedUi = localizedUi ?? new Dictionary<string, string>(StringComparer.Ordinal);
            Missions = missions ?? new MissionCatalogData();
            MusouMissions = musouMissions ?? new List<MusouMissionData>();
            PickDefaults();
        }

        public void PickDefaults()
        {
            P1FighterPicks.Clear();
            P2FighterPicks.Clear();
            P1AssistPick = P2AssistPick = null;
            SelectedMap = null;
            EnsureSelectionsFilled();
        }

        public void GoToLogo()
        {
            Screen = GameScreen.Logo;
            StatusToast = null;
        }

        public void GoToTitle()
        {
            Screen = GameScreen.Title;
            StatusToast = null;
        }

        public void GoToModeSelect()
        {
            Screen = GameScreen.ModeSelect;
            StatusToast = null;
        }

        public void GoToLoading()
        {
            EnsureSelectionsFilled();
            Screen = GameScreen.Loading;
            StatusToast = null;
        }

        public void GoToGameOver()
        {
            Screen = GameScreen.GameOver;
            StatusToast = null;
        }

        public void GoToCongratulate()
        {
            Screen = GameScreen.Congratulate;
            StatusToast = null;
        }

        public void OpenSettings() => Screen = GameScreen.Settings;
        public void OpenMoveList() => Screen = GameScreen.MoveList;
        public void OpenCredits() => Screen = GameScreen.Credits;
        public void OpenHowToPlay() => Screen = GameScreen.HowToPlay;

        public void SwapTeamOrder(int team, int i, int j)
        {
            var list = team == 1 ? P1FighterPicks : P2FighterPicks;
            if (list == null || i < 0 || j < 0 || i >= list.Count || j >= list.Count || i == j) return;
            var tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }

        public CatalogVariantEntry ResolveRandomFighter(string id)
        {
            if (string.IsNullOrEmpty(id) || !id.StartsWith("random", StringComparison.Ordinal))
                return null;
            int? comic = id == "random_bleach" ? 0 : (id == "random_naruto" ? 1 : (int?)null);
            var pool = Catalog.Fighters.FindAll(f => f.Extracted && !f.Id.StartsWith("xb_", StringComparison.Ordinal) && (!comic.HasValue || f.ComicType == comic.Value));
            if (pool.Count == 0) pool = Catalog.Fighters.FindAll(f => f.Extracted);
            return pool.Count > 0 ? pool[_rng.Next(pool.Count)] : null;
        }

        public CatalogVariantEntry ResolveRandomAssist(string id)
        {
            if (string.IsNullOrEmpty(id) || !id.StartsWith("random", StringComparison.Ordinal))
                return null;
            int? comic = id == "random_bleach" ? 0 : (id == "random_naruto" ? 1 : (int?)null);
            var pool = Catalog.Assists.FindAll(a => a.Extracted && (!comic.HasValue || a.ComicType == comic.Value));
            if (pool.Count == 0) pool = Catalog.Assists.FindAll(a => a.Extracted);
            return pool.Count > 0 ? pool[_rng.Next(pool.Count)] : null;
        }

        public CatalogMapEntry ResolveRandomMap()
        {
            var pool = Catalog.Maps.FindAll(m => m.Extracted);
            return pool.Count > 0 ? pool[_rng.Next(pool.Count)] : null;
        }

        public void StartModeSelection(GameMode mode)
        {
            SelectedMode = mode;
            ArcadeStageIndex = 0;
            ArcadeScore = 0;
            CanContinue = _stageScored = false;
            CurrentEnemyAttackRate = CurrentEnemyHpRate = 1f;
            CurrentMusouMission = null;
            SelectedMap = null;
            P1FighterPicks.Clear();
            P2FighterPicks.Clear();
            P1AssistPick = null;
            P2AssistPick = null;
            SelectStage = SelectStep.P1Fighter;
            Screen = GameScreen.Select;
            StatusToast = null;
        }

        public int RequiredTeamSize => GameModeUtil.IsTeamMode(SelectedMode) ? 3 : 1;

        public bool TrySelectFighter(CatalogVariantEntry entry)
        {
            if (entry == null) return false;
            if (entry.Id.StartsWith("random", StringComparison.Ordinal))
                entry = ResolveRandomFighter(entry.Id);
            if (entry == null) return false;
            if (!entry.Extracted)
            {
                StatusToast = $"Pack '{entry.Pack}' not extracted yet — run import_bvn.py --fighters {entry.Pack}";
                return false;
            }
            StatusToast = null;

            if (SelectStage == SelectStep.P1Fighter)
            {
                P1FighterPicks.Add(entry);
                if (P1FighterPicks.Count >= RequiredTeamSize)
                    SelectStage = SelectStep.P1Assist;
                return true;
            }
            if (SelectStage == SelectStep.P2Fighter)
            {
                P2FighterPicks.Add(entry);
                if (P2FighterPicks.Count >= RequiredTeamSize)
                    SelectStage = SelectStep.P2Assist;
                return true;
            }
            return false;
        }

        public bool TrySelectAssist(CatalogVariantEntry entry)
        {
            if (entry == null) return false;
            if (entry.Id.StartsWith("random", StringComparison.Ordinal))
                entry = ResolveRandomAssist(entry.Id);
            if (entry == null) return false;
            if (!entry.Extracted)
            {
                StatusToast = $"Assist '{entry.Pack}' not extracted yet — run import_bvn.py --assists {entry.Pack}";
                return false;
            }
            StatusToast = null;

            if (SelectStage == SelectStep.P1Assist)
            {
                P1AssistPick = entry;
                if (GameModeUtil.IsArcade(SelectedMode) || SelectedMode == GameMode.MusouArcade || SelectedMode == GameMode.Survivor)
                {
                    PopulateArcadeOrMusouOpponents();
                    SelectStage = SelectStep.Ready;
                }
                else
                {
                    SelectStage = SelectStep.P2Fighter;
                }
                return true;
            }
            if (SelectStage == SelectStep.P2Assist)
            {
                P2AssistPick = entry;
                SelectStage = SelectStep.Map;
                return true;
            }
            return false;
        }

        public bool TrySelectMap(CatalogMapEntry mapEntry)
        {
            if (SelectStage != SelectStep.Map || mapEntry == null) return false;
            if (mapEntry.Id == "random" || mapEntry.Pack == "random")
                mapEntry = ResolveRandomMap();
            if (mapEntry == null) return false;
            if (!mapEntry.Extracted)
            {
                StatusToast = $"Map '{mapEntry.Pack}' not extracted yet — run import_bvn.py --maps {mapEntry.Pack}";
                return false;
            }
            StatusToast = null;
            SelectedMap = mapEntry;
            SelectStage = SelectStep.Ready;
            return true;
        }

        public int TotalArcadeStages
        {
            get
            {
                if (SelectedMode == GameMode.MusouArcade && MusouMissions.Count > 0)
                    return MusouMissions.Count;
                int comic = P1FighterPicks.Count > 0 ? P1FighterPicks[0].ComicType : 0;
                var ladder = Missions.GetLadder(comic, GameModeUtil.IsTeamMode(SelectedMode));
                return ladder != null && ladder.Stages.Count > 0 ? ladder.Stages.Count : 6;
            }
        }

        public void PopulateArcadeOrMusouOpponents()
        {
            P2FighterPicks.Clear();
            CurrentEnemyAttackRate = 1f;
            CurrentEnemyHpRate = 1f;
            CurrentMusouMission = null;

            var extracted = new List<CatalogVariantEntry>();
            foreach (var f in Catalog.Fighters)
                if (f.Extracted) extracted.Add(f);
            if (extracted.Count == 0) return;

            var extractedAssists = new List<CatalogVariantEntry>();
            foreach (var a in Catalog.Assists)
                if (a.Extracted) extractedAssists.Add(a);

            var extractedMaps = new List<CatalogMapEntry>();
            foreach (var m in Catalog.Maps)
                if (m.Extracted) extractedMaps.Add(m);

            int need = RequiredTeamSize;
            int comic = P1FighterPicks.Count > 0 ? P1FighterPicks[0].ComicType : 0;

            if (SelectedMode == GameMode.MusouArcade && MusouMissions.Count > 0)
            {
                CurrentMusouMission = MusouMissions[BvnConfig.ClampI(ArcadeStageIndex, 0, MusouMissions.Count - 1)];
                CurrentEnemyAttackRate = 1f + (CurrentMusouMission.EnemyLevel - 1) * 0.1f;
                if (!string.IsNullOrEmpty(CurrentMusouMission.Map) &&
                    Catalog.MapById.TryGetValue(CurrentMusouMission.Map, out var mmap) && mmap.Extracted)
                    SelectedMap = mmap;
                else if (extractedMaps.Count > 0)
                    SelectedMap = extractedMaps[ArcadeStageIndex % extractedMaps.Count];

                for (int i = 0; i < need; i++)
                    P2FighterPicks.Add(extracted[(ArcadeStageIndex + i + 1) % extracted.Count]);
                if (extractedAssists.Count > 0)
                    P2AssistPick = extractedAssists[ArcadeStageIndex % extractedAssists.Count];
                return;
            }

            if (GameModeUtil.IsArcade(SelectedMode) && Missions.Ladders.Count > 0)
            {
                var ladder = Missions.GetLadder(comic, GameModeUtil.IsTeamMode(SelectedMode));
                if (ladder != null && ladder.Stages.Count > 0)
                {
                    var stage = ladder.Stages[BvnConfig.ClampI(ArcadeStageIndex, 0, ladder.Stages.Count - 1)];
                    CurrentEnemyAttackRate = stage.AttackRate > 0f ? stage.AttackRate : 1f;
                    CurrentEnemyHpRate = stage.HpRate > 0f ? stage.HpRate : 1f;
                    for (int i = 0; i < need; i++)
                    {
                        CatalogVariantEntry picked = null;
                        if (i < stage.Fighters.Count &&
                            Catalog.FighterById.TryGetValue(stage.Fighters[i], out var mf) && mf.Extracted)
                        {
                            picked = mf;
                        }
                        P2FighterPicks.Add(picked ?? extracted[(ArcadeStageIndex + i + 1) % extracted.Count]);
                    }
                    if (!string.IsNullOrEmpty(stage.Assister) &&
                        Catalog.AssistById.TryGetValue(stage.Assister, out var ma) && ma.Extracted)
                        P2AssistPick = ma;
                    else if (extractedAssists.Count > 0)
                        P2AssistPick = extractedAssists[ArcadeStageIndex % extractedAssists.Count];

                    if (!string.IsNullOrEmpty(stage.Map) &&
                        Catalog.MapById.TryGetValue(stage.Map, out var mm) && mm.Extracted)
                        SelectedMap = mm;
                    else if (extractedMaps.Count > 0)
                        SelectedMap = extractedMaps[ArcadeStageIndex % extractedMaps.Count];
                    return;
                }
            }

            for (int i = 0; i < need; i++)
            {
                var pick = extracted[(ArcadeStageIndex + i + 1) % extracted.Count];
                P2FighterPicks.Add(pick);
            }
            if (extractedAssists.Count > 0)
                P2AssistPick = extractedAssists[ArcadeStageIndex % extractedAssists.Count];
            if (extractedMaps.Count > 0)
                SelectedMap = extractedMaps[ArcadeStageIndex % extractedMaps.Count];
        }

        public void EnterBattle()
        {
            EnsureSelectionsFilled();
            CanContinue = false;
            Screen = GameScreen.Battle;
        }

        public void OnMatchFinished(int winnerTeam)
        {
            LastWinnerTeam = winnerTeam;
            if (IsCampaign && winnerTeam == 2)
            {
                CanContinue = false;
                ContinueCountdownSec = 9;
                Screen = GameScreen.Continue;
                return;
            }
            Screen = GameScreen.Victory;
            CanContinue = IsCampaign && winnerTeam == 1 && ArcadeStageIndex + 1 < TotalArcadeStages;
            if (winnerTeam != 1 || _stageScored) return;
            _stageScored = true;
            if (GameModeUtil.IsArcade(SelectedMode))
            {
                ArcadeScore += 1000;
                Profile.ArcadeHighScore = Math.Max(Profile.ArcadeHighScore, ArcadeScore);
            }
            if (SelectedMode == GameMode.MusouArcade)
            {
                int waves = CurrentMusouMission?.Waves.Count > 0 ? CurrentMusouMission.Waves.Count : 5;
                Profile.MusouBestWave = Math.Max(Profile.MusouBestWave, waves);
            }
        }

        public bool ContinueFromDefeat()
        {
            if (Screen != GameScreen.Continue) return false;
            ArcadeScore = ArcadeScore / 2;
            _stageScored = false;
            EnterBattle();
            return true;
        }

        public bool AdvanceStage()
        {
            if (Screen != GameScreen.Victory || !CanContinue) return false;
            CanContinue = _stageScored = false;
            ArcadeStageIndex++;
            PopulateArcadeOrMusouOpponents();
            return true;
        }

        private void FillRoster(List<CatalogVariantEntry> picks, List<CatalogVariantEntry> available, int offset)
        {
            if (available.Count == 0) return;
            for (int i = 0; i < available.Count && picks.Count < RequiredTeamSize; i++)
            {
                var next = available[(offset + i) % available.Count];
                if (!picks.Exists(p => p.Pack == next.Pack)) picks.Add(next);
            }
            while (picks.Count < RequiredTeamSize) picks.Add(available[(offset + picks.Count) % available.Count]);
        }

        public void EnsureSelectionsFilled()
        {
            if (P1FighterPicks.Count < RequiredTeamSize || P2FighterPicks.Count < RequiredTeamSize)
            {
                var available = Catalog.Fighters.FindAll(f => f.Extracted);
                FillRoster(P1FighterPicks, available, 0);
                if ((IsCampaign || SelectedMode == GameMode.Survivor) && P2FighterPicks.Count == 0)
                    PopulateArcadeOrMusouOpponents();
                int offset = available.FindIndex(f => !P1FighterPicks.Exists(p => p.Pack == f.Pack));
                FillRoster(P2FighterPicks, available, Math.Max(0, offset));
            }
            P1AssistPick ??= Catalog.Assists.Find(a => a.Extracted);
            P2AssistPick ??= Catalog.Assists.Find(a => a.Extracted && a != P1AssistPick) ?? P1AssistPick;
            SelectedMap ??= Catalog.Maps.Find(m => m.Extracted);
        }
    }
}
