# Bleach vs Naruto 3.7 — Unity 6 LTS Port

C# + UGUI + 2D SpriteRenderer port of **Bleach vs Naruto v3.7 Alpha** (`MiokoTech/BleachVsNaruto` + `5DPLAY-Game-Studio/BleachVsNaruto_TagAssets`) targeting **Unity 6000.0.62f1** on **PC (Linux / Windows)** and **Android (ARM64 / x86_64)**.

## Quick Start

1. Open `unity/` in **Unity 6 LTS (`6000.0.62f1`)**.
2. Open scene `Assets/Scenes/Main.unity` (`BVN -> Configure Build Settings`, `BVN -> Run Core Self-Tests`).
3. Press **Play**.

## Controls

### Player 1 (Keyboard / PC)
- Move / Guard / Platform Drop: `W A S D`
- Light Attack / Combos: `J` (`S+J`, `W+J`)
- Jump / Double Jump: `K` (`S+K` drop through platform)
- Dash / Air Dash: `L`
- Ghost Step / Ghost Jump (`60 Qi + 80 Energy`): `S+L` / `W+L` (also Air Ghost Jump Down `S+L`)
- Special Skill: `U` (`S+U`, `W+U`)
- Bisha (1+ Qi) / Super Bisha (`S+I`, 3 Qi): `I` (`W+I`, `S+I`)
- Assist Partner (`援助`) / Burst Escape (`灵压爆发` / `替身`, when hurt + 1 Qi): `O`
- Bankai / Transform (3 Qi): `P` or `T`
- Just Defense: guard (`S`) within 6 frames before impact (no guard energy cost)

### Player 2 (Local Versus)
- Move: Arrow Keys (`← ↑ ↓ →`)
- Actions (`Atk / Jmp / Dash / Skill / Bisha / Assist / Bankai`): `Numpad 1/2/3/4/5/6/9` (TKL fallback: `Del / End / PgDn / Ins / Home / PgUp / \`)

### Training Hotkeys
- `F1`: Cycle Dummy Mode (`Stand` / `AlwaysGuard` / `RandomGuard` / `CpuCombat`)
- `F2`: Toggle Hitbox / Bodybox Wireframes
- `F5`: Reset positions, HP, Qi, and Energy

### Android Touch Controls
The virtual pad appears automatically on mobile. On desktop, enable **Settings → Touch Virtual Pad** to preview it. Hold a direction with one finger and tap an action with another. Slide between buttons to change actions. Tap **JUMP** twice for a double jump or hold **Down** and tap **JUMP** to drop through a platform.

Use **Ⅱ** or the Android Back button to pause. Training also offers **Cycle Dummy**, **Toggle Hitboxes** and **Reset Positions** in the pause menu. Switching apps pauses the fight. Resume explicitly to continue.

Character selection starts with playable entries. **Auto-pick remaining** keeps the selected team members. In campaign modes, **Rematch** repeats the current stage and **Continue** advances after a win.

## Expanding the Roster & Re-extracting Assets

The full BVN 3.7 metadata catalog (`71` fighter packs, `45` assist packs, `20` maps, portraits, map previews, all `22` BGMs, official Flash `UI/` graphics + `8` UI SFX, `49` animated `Effects/` VFX clips + `31` combat SFX, `font1` bitmap font, and `mission.json` / `musou` configs) is imported into `unity/Assets/Resources/BVN/` (~`47.52 MB`). Full SWF sprite atlases + AS3 timeline ASTs are pre-extracted for the starter roster (`ichigo`, `naruto`, `sasuke`, `rukia`, `byakuya`, `kakashi`; assists `kon`, `naruto`, `sakura`, `yoruichi`; maps `xianshi`, `muyecun`, `shuangji`, `pubu`).

Extract additional packs or inspect SWFs directly using `tools/bvn_import/` and the standalone pure-Python `tools/swf_decompiler/`:

```bash
# Extract additional characters, assists, or maps (requires FFDec + JDK 17 + tools/.venv)
tools/.venv/bin/python tools/bvn_import/import_bvn.py --fighters aizen ulquiorra --assists itachi --maps liuhunjie
tools/.venv/bin/python tools/bvn_import/import_bvn.py --all

# Inspect or extract any SWF with the standalone Python SWF decompiler
PYTHONPATH=tools tools/.venv/bin/python -m swf_decompiler inspect source/tag-assets/shared/lib/swf/mob_ui.swf
```

## GitHub Actions CI Build (`game-ci/unity-builder@v6.0.0`)

Workflow [.github/workflows/build-release.yml](.github/workflows/build-release.yml) runs Python/Unity verification tests, Unity Core Self-Tests (`BvnBuildPreprocessor`), and builds for **Linux x64**, **Windows x64**, and **Android** (`6000.0.62f1`, `cliVersion: v0.1.77`):

1. Push this project to your GitHub repository.
2. Add GitHub Repository **Secrets** (`Settings -> Secrets and variables -> Actions`):
   - **Unity 6 Personal**: `UNITY_EMAIL` and `UNITY_PASSWORD` (Unity 6 uses entitlement-based activation — do **not** set `UNITY_LICENSE` `.ulf`).
   - **Unity 6 Pro/Enterprise**: `UNITY_EMAIL`, `UNITY_PASSWORD`, and `UNITY_SERIAL`.
3. Run **Build & Verify BVN Unity 6** via **Actions -> workflow_dispatch** (or push to `main`/`master`) to download `BleachVsNaruto-linux-x64`, `BleachVsNaruto-windows-x64`, and `BleachVsNaruto-android`.

See [docs/architecture.md](docs/architecture.md) and [PORT_PROGRESS.md](PORT_PROGRESS.md) for architecture details and verification status.
