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
        Credits = 7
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
            CatalogVariantEntry firstExtracted = null;
            CatalogVariantEntry secondExtracted = null;
            foreach (var f in Catalog.Fighters)
            {
                if (!f.Extracted) continue;
                if (firstExtracted == null) firstExtracted = f;
                else if (secondExtracted == null && f.Pack != firstExtracted.Pack) { secondExtracted = f; break; }
            }
            if (firstExtracted != null) P1FighterPicks.Add(firstExtracted);
            if (secondExtracted != null) P2FighterPicks.Add(secondExtracted);
            else if (firstExtracted != null) P2FighterPicks.Add(firstExtracted);

            foreach (var a in Catalog.Assists)
            {
                if (!a.Extracted) continue;
                if (P1AssistPick == null) P1AssistPick = a;
                else { P2AssistPick = a; break; }
            }
            if (P2AssistPick == null) P2AssistPick = P1AssistPick;

            foreach (var m in Catalog.Maps)
            {
                if (m.Extracted) { SelectedMap = m; break; }
            }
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

        public void OpenSettings() => Screen = GameScreen.Settings;
        public void OpenMoveList() => Screen = GameScreen.MoveList;
        public void OpenCredits() => Screen = GameScreen.Credits;

        public void StartModeSelection(GameMode mode)
        {
            SelectedMode = mode;
            ArcadeStageIndex = 0;
            ArcadeScore = 0;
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
            Screen = GameScreen.Battle;
        }

        public void OnMatchFinished(int winnerTeam)
        {
            if (GameModeUtil.IsArcade(SelectedMode) && winnerTeam == 1 && ArcadeStageIndex + 1 < TotalArcadeStages)
            {
                ArcadeScore += 1000;
                if (ArcadeScore > Profile.ArcadeHighScore) Profile.ArcadeHighScore = ArcadeScore;
                ArcadeStageIndex++;
                PopulateArcadeOrMusouOpponents();
                Screen = GameScreen.Victory;
                return;
            }
            if (SelectedMode == GameMode.MusouArcade && winnerTeam == 1)
            {
                int waves = CurrentMusouMission != null && CurrentMusouMission.Waves.Count > 0
                    ? CurrentMusouMission.Waves.Count : 5;
                Profile.MusouBestWave = Math.Max(Profile.MusouBestWave, waves);
            }
            Screen = GameScreen.Victory;
        }

        public void EnsureSelectionsFilled()
        {
            if (P1FighterPicks.Count == 0 || P2FighterPicks.Count == 0 || SelectedMap == null)
                PickDefaults();
            if (P1AssistPick == null)
                foreach (var a in Catalog.Assists) if (a.Extracted) { P1AssistPick = a; break; }
            if (P2AssistPick == null)
                P2AssistPick = P1AssistPick;
        }
    }
}
