# Port Progress — Bleach vs Naruto 3.7 -> Unity 6 LTS (`6000.0.62f1`)

## Ported & Implemented

- **Standalone Python SWF Decompiler (`tools/swf_decompiler/`)**:
  - Pure-Python parser (`bitstream.py`, `swf_parser.py`, `extractors.py`, `cli.py`) supporting `FWS`, `CWS` (with tolerant `zlib.decompressobj` for DoSWF-protected SWFs), and `ZWS`, nested `DefineBinaryData` SWF unpacking (used by `win_ui.swf`), `DefineShape*`, `PlaceObject2/3`, `RemoveObject*`, `DefineSound` (MP3 SeekSamples strip + PCM WAV), `DefineBits*`/`JPEGTables`/`DefineBitsLossless*` RGBA PNGs, `DefineSprite` timelines, `SymbolClass`, and `DoABC`/`DoABCDefine` metadata inspection.
- **Official Flash VFX, SFX & UI Pipeline (`tools/bvn_import/`)**:
  - `RenderSwfBatch.java`: In-memory JPEXS FFDec renderer/extractor stripping debug shapes (`bdmn`, `atm*`, `*atm`, `*chkm`, `AImain`, watermarks) directly in `DefineSpriteTag` memory, plus raw bitmap symbol export and named frame rendering.
  - `extract_effects_and_ui.py`: Extracted `49` animated VFX timeline clips across `4` shared atlases (`53` `EffectModel.as` entries + `31` official combat SFX under `unity/Assets/Resources/BVN/Effects/` and `Audio/effects/`) and `99` official Flash UI sprites + `8` UI SFX (`unity/Assets/Resources/BVN/UI/`, `Audio/ui/`).
  - `as3_timeline.py`, `pack_atlas.py`, `swf_extract.py`, `import_bvn.py`: Full 3.7 catalog (`71` fighter packs, `45` assist packs, `20` maps), all portraits & map previews, all 22 BGMs + step SFX + `font1` bitmap font, `mission.json` / `musou` configs, and starter SWF extraction (`ichigo`, `naruto`, `sasuke`, `rukia`, `byakuya`, `kakashi`; assists `kon`, `naruto`, `sakura`, `yoruichi`; maps `xianshi`, `muyecun`, `shuangji`, `pubu`) totaling `47.52 MB` under `unity/Assets/Resources/BVN/`.
- **Pure C# Simulation Core (`unity/Assets/Scripts/Core/`, zero UnityEngine/UnityEditor)**:
  - `BvnConfig`, `BvnEnums`, `JsonMini`, `BvnDataModels` (`EffectCatalogData`, `MissionCatalogData`, `MusouMissionData`), `InputSnapshot`, `FighterActionFlags`, `HitModel`, `TimelineAstVm`, `FighterEntity` (Bleach `DoEnergyExplode`, Naruto `DoReplaceSkill`, 3-mode Ghost Step/Jump/JumpDown, 6-frame Just Defense, 3-mode Floor Bounce `Tan`/`Normal`/`Heavy`, elemental status/tints, buff auras), `ProjectileEntity` (clash HP depletion), `AssisterEntity`, `FighterAiController`, `CameraController2D`, `MatchEngine` (`BlackBackPause`, simultaneous hit trades, projectile clashes, KO slow-down/`kobg`, authentic `mission.json` / `musou` wave spawning), `GameFlowController`, `SaveProfile`, `BvnSelfTests` (14 deterministic test suites).
- **Unity 6 Presentation, UGUI, Input, Audio & Editor (`unity/Assets/Scripts/Unity/`, `Assets/Editor/`)**:
  - `BvnBitmapFont` (`font1.xml` + `font1.png`), `BvnAssetLoader` (`PPU = 1` pivot-exact slicing for fighters/effects/UI + `mission.json`/`musou` loading), `StageRenderer` (Y-down -> Y-up, parallax, `BlackBackPause` backdrop dimming, animated Flash VFX clips with `BVN/SpriteAdditive` shader, elemental tints & persistent fire/ice/shock/buff auras, `bisha_face` + `kobg` cut-ins, F2 hitboxes), `AudioController` (BGM + official Flash combat/UI AudioClips with PCM synth fallback), `InputDriver`, `BvnUiManager` (skinned official Flash UI menus, battle HUD bars/win orbs/sprite digits/banners, movelist chart, touch pad), `BvnGameRoot`, and Editor build preprocessor (`BvnBuildPreprocessor` running `BvnSelfTests.RunAll()` before Player builds) + menu checks.
- **CI & Docs**: `.github/workflows/build-release.yml` (`game-ci/unity-builder@v6.0.0`, `cliVersion: v0.1.77`, entitlement activation via `UNITY_EMAIL` + `UNITY_PASSWORD`), `README.md`, `docs/architecture.md`.

## Verified Offline

- `tools/.venv/bin/pytest -v tools/swf_decompiler/tests tools/bvn_import/tests`: **19/19 tests passed** (6 SWF decompiler tests including self-contained CI synthetic FWS/CWS test + 6 AS3 timeline tests + 7 importer/Effects/UI/budget output tests).
- `tools/.venv/bin/python tools/bvn_import/verify_unity_project.py`: **0 errors** across 27 C# files, shader/meta GUID uniqueness checks, `Main.unity` & `EditorBuildSettings.asset` links, `Resources.Load` targets, Unity 6 API rules, and 42 JSON manifests.
- Static C# ambiguity & import check: **0 issues** (`0` `Math.Clamp`, `0` `UnityEngine`/`UnityEditor` in `Core/`, `0` `UnityEditor` in `Unity/`, `0` unqualified `Debug`/`Random`/`Object` collisions).
- The C# simulation tests cover buffered jumps, guard damage, meter timing, repeated hit regions, simultaneous Musou KOs, team rotation, timeouts, training reset and campaign scoring. All 14 suites passed in a standalone C# runner.
- The starter roster was exercised in 144 CPU first rounds across four maps. A Linux player using the updated scripts was checked at 1600×720 through selection, combat, pause, training controls, Musou wave changes and team replacement.

## Remaining checks and limitations

- Physical Android touch, device cutouts and performance still need device testing. The desktop checks use a simulated display.
- Some moves reference parent timeline poses absent from the starter data. For example, the normal ultimate of the second Byakuya form can return to idle and refund its cost without changing pose.
- The available roster and maps are limited to the imported packs listed above. Successful matches and build checks alone do not establish visual or timing parity with a reference release.
