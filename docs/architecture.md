# Architecture Overview

## Layered Design

```text
  unity/Assets/Scripts/Core/        (Pure C#, zero UnityEngine/UnityEditor, AOT-safe)
     ├─ BvnConfig.cs                Exact 60Hz/30Hz physics, gravity, energy, qi, ghost-step & floor-bounce constants
     ├─ BvnEnums.cs                 Action states, hit types, floor-bounce types, game modes, SpecialFrame labels
     ├─ JsonMini.cs                 Zero-reflection recursive-descent JSON reader/writer
     ├─ BvnDataModels.cs            Catalog, SpriteTimelineData, MapBundleData, EffectCatalogData, Mission/Musou models, HitVo, events
     ├─ InputSnapshot.cs            Deterministic tick input struct + 2-frame buffer + GhostStep/Jump/JumpDown
     ├─ TimelineAstVm.cs            Interpreter for deobfuscated AS3 frame ASTs (~90 APIs)
     ├─ FighterEntity.cs            Physics, platforms, cancels, 6f Just Defense, guard break, 3-mode floor bounce, EnergyExplode, ReplaceSkill, Ghost Step/Jump, elemental status & buff auras
     ├─ ProjectileEntity.cs         Bullets, spawned child attacker timelines, and clash HP depletion
     ├─ AssisterEntity.cs           Assist character timeline + owner buff calls
     ├─ FighterAiController.cs      6 difficulty levels using AImain hitRange rects
     ├─ CameraController2D.cs       Dynamic zoom/focus/stage-clamp + camera shake
     ├─ MatchEngine.cs              60Hz sim / 30Hz animate, BlackBackPause, hitstop, simultaneous trades, projectile clashes, VS/Arcade/Training/Musou waves
     ├─ GameFlowController.cs       Screen state machine + MissionCatalogData / MusouMissionData ladder progression
     └─ BvnSelfTests.cs             Deterministic C# test suite (8 test groups)

  unity/Assets/Scripts/Unity/       (UGUI + 2D SpriteRenderer presentation)
     ├─ BvnBitmapFont.cs            BMFont (font1.xml + font1.png) glyph slicer and sprite renderer
     ├─ BvnAssetLoader.cs           Resources.Load + PPU=1 pivot-exact Sprite slicing for fighters, effects, UI, audio, and mission JSONs
     ├─ StageRenderer.cs            Flash Y-down -> Unity Y-up, parallax, BlackBack dimming, animated Flash VFX clips, elemental tints & buff auras, cut-ins, F2 hitboxes
     ├─ AudioController.cs          BGM + official Flash combat/UI AudioClips with PCM synth fallback
     ├─ InputDriver.cs              Keyboard P1/P2 + Android virtual pad bridge
     ├─ BvnUiManager.cs             Skinned official UI (title/select/settings/movelist/victory), battle HUD with sprite bars/orbs/digits/banners, touch pad
     └─ BvnGameRoot.cs              Fixed timestep accumulator + Mission/Musou/Effects bootstrap

  tools/swf_decompiler/             (Standalone pure-Python SWF/ABC decompiler)
     ├─ bitstream.py                Bit-level SWF reader (RECT, MATRIX, CXFORMWITHALPHA)
     ├─ swf_parser.py               FWS/CWS (tolerant zlib for DoSWF)/ZWS tag & nested DefineBinaryData parser
     ├─ extractors.py               DefineShape, DefineSound (MP3/PCM), DefineBits*, SymbolClass, DoABC inspection
     └─ cli.py / __main__.py        CLI for inspect, extract-sprites, extract-sounds, extract-abc

  tools/bvn_import/                 (Offline BVN 3.7 SWF/AS3 extraction pipeline)
     ├─ RenderSwfBatch.java         In-memory FFDec DefineSpriteTag stripping, raw sprite export & timeline/frame renderer
     ├─ extract_effects_and_ui.py   EffectModel.as (49 VFX clips, 53 defs, 4 atlases, 31 SFX) + official Flash UI/SFX extractor (99 assets, 8 SFX)
     ├─ as3_timeline.py             DoSWF deobfuscator (dead branch + §§push/pop) + AS3 AST parser
     ├─ pack_atlas.py               2048x2048 RGBA shelf packer with 1px gutter
     ├─ swf_extract.py              Variant/child/assist/map/sound/bsface extraction + .meta writer
     └─ import_bvn.py               CLI entry point (--fighters/--assists/--maps/--effects/--ui/--all)
```

## Coordinate Mapping

All gameplay physics, velocities, gravity (`G_ADD = 1.2`, `G = 12`), floor platforms, and `bdmn` / `*atm` rectangles remain in Flash Y-down pixel coordinates (`800x600` virtual viewport). Only presentation converts `(flashX, flashY)` to Unity world coordinates `(flashX, -flashY)` with `pixelsPerUnit = 1f` and orthographic camera size `300f / zoom`.

Sprite atlas frames store Pillow top-down `(x, y, w, h)` and Flash local registration offsets `(ox, oy)`. `BvnAssetLoader.cs` converts `y` to Unity bottom-up texture coordinates (`texH - y - h`) and sets `pivot = (-ox / w, (oy + h) / h)`.
