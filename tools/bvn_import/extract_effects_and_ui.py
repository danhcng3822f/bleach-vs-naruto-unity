#!/usr/bin/env python3
"""Extract official Flash VFX sprites + 31 combat SFX from effect.swf and official UI graphics/SFX."""

from __future__ import annotations

import argparse
import glob
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path
from typing import Any

from PIL import Image

TOOLS_DIR = Path(__file__).resolve().parents[1]
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))
if str(Path(__file__).resolve().parent) not in sys.path:
    sys.path.insert(0, str(Path(__file__).resolve().parent))

import swf_decompiler
import swf_extract

DEFAULT_EFFECT_SWF = Path("/home/danhluong/Workspace/BVSN-Coderetry/build/assets-unpacked/assets/effect.swf")
DEFAULT_UI_BIN_DIR = Path("/home/danhluong/Workspace/BVSN-Coderetry/game-export/binaryData")
DEFAULT_UI_SOUNDS_DIR = Path("/home/danhluong/Workspace/BVSN-Coderetry/game-export/sounds")

# Exact definitions ported from EffectModel.as
EFFECT_MODEL_DEFS: dict[str, dict[str, Any]] = {
    "bisha": {"className": "XG_bs", "sound": "snd_bs", "blendMode": "add"},
    "bisha_super": {"className": "XG_cbs", "sound": "snd_cbs", "blendMode": "add"},
    "dash": {"className": "XG_rush", "sound": "snd_dash_air"},
    "dash_air": {"className": "XG_rush_air", "sound": "snd_dash_air"},
    "jump": {"className": "XG_jump", "sound": "snd_jump"},
    "jump_air": {"className": "XG_jump_air", "sound": "snd_jump", "blendMode": "add"},
    "touch_floor": {"className": "XG_luodi", "sound": "snd_luodi"},
    "hit_floor": {"className": "XG_hitfloor", "sound": "snd_hitfloor"},
    "hit_floor_low": {"className": "xg_hitfloor_low", "sound": "snd_hitfloor_low"},
    "hit_floor_heavy": {"className": "xg_hitfllor_heavy", "sound": "snd_hitfloor_heavy"},
    "hit_floor_yan": {"className": "xg_hitfloor_yan", "blendMode": "lighten"},
    "hit_end": {"className": "xg_hitover"},
    "break_def": {
        "className": "XG_mfdjx",
        "sound": "snd_mfdjx",
        "blendMode": "add",
        "slowDown": {"rate": 1.5, "time": 1500},
        "freeze": 500,
        "shake": {"x": 6, "time": 400},
    },
    "fz_bleach": {"className": "XG_fz_bleach_mc", "sound": "snd_dash"},
    "fz_naruto": {"className": "XG_fz_naruto_mc", "sound": "snd_fz"},
    "replaceSp": {"className": "XG_tishen", "sound": "snd_fz"},
    "replaceSp2": {"className": "XG_tishen2"},
    "explodeSp": {"className": "XG_bsq", "sound": "snd_baoqi1"},
    "explodeSp2": {"className": "XG_baoqi", "sound": "snd_baoqi"},
    "ghost_step": {"className": "XG_ghost_step", "sound": "snd_ghost_step", "blendMode": "add"},
    "kobg": {"className": "kobg_effect_mc"},
    "bisha_face": {"className": "bisha_face_mc"},
    # Hit effects (HitType)
    "hit_11": {"className": "xg_catch_hit", "freeze": 400, "sound": "snd_hit_cache"},
    "hit_1": {"className": "XG_kan2", "sound": "snd_kan1", "freeze": 50, "blendMode": "add", "randRotate": True},
    "hit_6": {
        "className": "XG_kanx2",
        "sound": "snd_kan2",
        "freeze": 400,
        "blendMode": "add",
        "shine": {"color": 0xFFFFFF, "alpha": 0.2},
        "randRotate": True,
        "shake": {"pow": 6, "time": 400},
    },
    "hit_2": {"className": "XG_qdj", "sound": "snd_hit2", "blendMode": "add", "freeze": 50, "randRotate": True},
    "hit_3": {
        "className": "XG_qdjx",
        "sound": "snd_hit_heavy",
        "blendMode": "add",
        "randRotate": True,
        "freeze": 400,
        "shine": {"color": 0xFFFFFF, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    "hit_4": {"className": "XG_mfdj", "sound": "snd_hit2", "freeze": 50, "blendMode": "add", "randRotate": True},
    "hit_5": {
        "className": "XG_mfdjx",
        "sound": "snd_mfdjx",
        "freeze": 400,
        "blendMode": "add",
        "randRotate": True,
        "shine": {"color": 0xFFFFFF, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    "hit_7": {
        "className": "XG_fire",
        "sound": "snd_hit_fire",
        "blendMode": "add",
        "specialEffectId": "fire_ing",
        "freeze": 400,
        "shine": {"color": 0xFFFF67, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    "hit_8": {
        "className": "XG_ice",
        "sound": "snd_hit_ice",
        "blendMode": "add",
        "specialEffectId": "ice_ing",
        "freeze": 400,
        "shine": {"color": 0xA3E5F5, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    "hit_9": {
        "className": "XG_leidian",
        "sound": "snd_hit_dian",
        "blendMode": "add",
        "specialEffectId": "shock_ing",
        "freeze": 400,
        "shine": {"color": 0x8288D2, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    # Defense effects
    "defense_1": {"className": "XG_fykan", "sound": "snd_fykan", "freeze": 50, "blendMode": "add", "followDirect": True},
    "defense_6": {
        "className": "XG_fykanx",
        "sound": "snd_fykanx",
        "freeze": 400,
        "blendMode": "add",
        "followDirect": True,
        "shine": {"color": 0xFFFFFF, "alpha": 0.1},
        "shake": {"pow": 6, "time": 400},
    },
    "defense_2": {"className": "XG_fyq", "sound": "snd_def", "freeze": 50, "blendMode": "add", "followDirect": True},
    "defense_3": {
        "className": "XG_fyqx",
        "sound": "snd_defx",
        "freeze": 400,
        "blendMode": "add",
        "followDirect": True,
        "shine": {"color": 0xFFFFFF, "alpha": 0.1},
        "shake": {"pow": 6, "time": 400},
    },
    "defense_4": {"className": "XG_mffy", "sound": "snd_def", "freeze": 50, "blendMode": "add", "followDirect": True},
    "defense_5": {
        "className": "XG_mffyx",
        "sound": "snd_defx",
        "freeze": 400,
        "blendMode": "add",
        "followDirect": True,
        "shine": {"color": 0xFFFFFF, "alpha": 0.15},
        "shake": {"pow": 6, "time": 400},
    },
    "defense_7": {
        "className": "XG_fire_fy",
        "sound": "snd_defx",
        "freeze": 400,
        "blendMode": "add",
        "followDirect": True,
        "shine": {"color": 0xFFFF67, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    "defense_8": {
        "className": "XG_ice_fy",
        "sound": "snd_defx",
        "freeze": 400,
        "blendMode": "add",
        "followDirect": True,
        "shine": {"color": 0xA3E5F5, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    "defense_9": {
        "className": "XG_dian_fy",
        "sound": "snd_defx",
        "freeze": 400,
        "blendMode": "add",
        "followDirect": True,
        "shine": {"color": 0x8288D2, "alpha": 0.2},
        "shake": {"pow": 6, "time": 400},
    },
    # Elemental persistent effects
    "fire_ing": {"className": "xg_fire_ing", "blendMode": "add", "isSpecial": True, "targetColorOffset": [-255, -255, -255]},
    "ice_ing": {"className": "xg_ice_ing", "blendMode": "add", "isSpecial": True, "targetColorOffset": [0, 0, 255]},
    "shock_ing": {"className": "xg_dian_ing", "blendMode": "add", "isSpecial": True, "targetColorOffset": [50, -75, 255]},
    # Buff bursts & persistent auras
    "buff_effect_speed": {"className": "xg_buff_effect_speed", "blendMode": "add"},
    "buff_effect_power": {"className": "xg_buff_effect_power", "blendMode": "add"},
    "buff_effect_defense": {"className": "xg_buff_effect_defense", "blendMode": "add"},
    "buff_speed": {"className": "xg_buff_speed", "blendMode": "add", "isBuff": True},
    "buff_power": {"className": "xg_buff_power", "blendMode": "add", "isBuff": True},
    "buff_defense": {"className": "xg_buff_defense", "blendMode": "add", "isBuff": True},
    # Steel body hits
    "steel_hit_kan": {"className": "XG_kan2", "sound": "snd_hit11", "freeze": 400, "blendMode": "add", "randRotate": True, "isSteelHit": True},
    "steel_hit_qdj": {"className": "XG_qdj", "sound": "snd_hit11", "freeze": 400, "blendMode": "add", "randRotate": True, "isSteelHit": True},
    "steel_hit_mfdj": {"className": "XG_mfdj", "sound": "snd_hit11", "freeze": 400, "blendMode": "add", "randRotate": True, "isSteelHit": True},
}


def _pack_multi_clips_shared_atlases(
    clip_dirs: dict[str, Path],
    out_dir: Path,
    max_size: int = 2048,
    padding: int = 1,
) -> dict[str, Any]:
    """Pack multiple sprite timelines into shared atlas pages while preserving per-clip metadata."""
    # Gather every unique frame image across clips
    all_items: list[tuple[str, int, Path, int, int, int, int]] = []
    clip_raw: dict[str, dict[str, Any]] = {}

    for cname, cdir in sorted(clip_dirs.items()):
        meta_file = cdir / "metadata.json"
        if not meta_file.exists():
            continue
        meta = json.loads(meta_file.read_text(encoding="utf-8"))
        clip_raw[cname] = meta
        seen: dict[int, tuple[int, int, int, int]] = {}
        for fr in meta.get("frames", []):
            si = int(fr.get("s", -1))
            if si >= 0 and si not in seen:
                seen[si] = (int(fr["w"]), int(fr["h"]), int(fr["ox"]), int(fr["oy"]))
        for si, (w, h, ox, oy) in sorted(seen.items()):
            png = cdir / "frames" / f"frame_{si:04d}.png"
            if png.exists():
                all_items.append((cname, si, png, w, h, ox, oy))

    all_items.sort(key=lambda t: (-t[4], -t[3], t[0], t[1]))

    pages: list[dict[str, Any]] = []
    global_sprites: list[dict[str, int]] = []
    clip_remaps: dict[str, dict[int, int]] = {c: {} for c in clip_raw}

    cur_batch: list[tuple[str, int, Path, int, int, int, int, int, int]] = []
    cur_x = padding
    cur_y = padding
    row_h = 0
    page_w = 0
    page_h = 0

    def _flush() -> None:
        nonlocal cur_batch, cur_x, cur_y, row_h, page_w, page_h
        if not cur_batch:
            return
        pw = ((max(4, page_w + padding) + 3) // 4) * 4
        ph = ((max(4, page_h + padding) + 3) // 4) * 4
        pw = min(max_size, pw)
        ph = min(max_size, ph)
        atlas = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
        pidx = len(pages)
        pname = f"atlas_{pidx}.png"
        for cname, local_si, png_path, x, y, w, h, ox, oy in cur_batch:
            with Image.open(png_path) as im:
                atlas.paste(im.convert("RGBA"), (x, y))
            gi = len(global_sprites)
            global_sprites.append({"p": pidx, "x": x, "y": y, "w": w, "h": h, "ox": ox, "oy": oy})
            clip_remaps[cname][local_si] = gi
        out_dir.mkdir(parents=True, exist_ok=True)
        atlas.save(out_dir / pname, "PNG", optimize=True)
        pages.append({"file": pname, "w": pw, "h": ph})
        cur_batch = []
        cur_x = padding
        cur_y = padding
        row_h = 0
        page_w = 0
        page_h = 0

    for cname, si, png_path, w, h, ox, oy in all_items:
        if w + 2 * padding > max_size or h + 2 * padding > max_size:
            continue
        if cur_x + w + padding > max_size:
            cur_x = padding
            cur_y += row_h + padding
            row_h = 0
        if cur_y + h + padding > max_size:
            _flush()
        cur_batch.append((cname, si, png_path, cur_x, cur_y, w, h, ox, oy))
        row_h = max(row_h, h)
        page_w = max(page_w, cur_x + w)
        page_h = max(page_h, cur_y + h)
        cur_x += w + padding

    _flush()

    clips_out: dict[str, Any] = {}
    for cname, meta in clip_raw.items():
        remap = clip_remaps[cname]
        frames_out = []
        for fr in meta.get("frames", []):
            nf = dict(fr)
            si = int(nf.get("s", -1))
            nf["s"] = remap.get(si, -1) if si >= 0 else -1
            frames_out.append(nf)
        clips_out[cname] = {
            "spriteId": meta.get("spriteId", 0),
            "frameCount": meta.get("frameCount", len(frames_out)),
            "frames": frames_out,
        }

    return {"atlases": pages, "sprites": global_sprites, "clips": clips_out}


def extract_effects(
    effect_swf: Path,
    unity_res: Path,
    cache_root: Path,
    cp: str,
) -> dict[str, Any]:
    """Extract all 31 combat SFX and render + pack all EffectModel VFX timelines."""
    if not effect_swf.exists():
        raise FileNotFoundError(f"effect.swf not found at {effect_swf}")

    # 1. Extract all 31 SFX cleanly using our custom pure-Python SWF decompiler
    audio_dir = unity_res / "Audio/effects"
    if audio_dir.exists():
        shutil.rmtree(audio_dir)
    audio_dir.mkdir(parents=True, exist_ok=True)
    parsed_fx = swf_decompiler.parse_swf(effect_swf)
    snd_res = swf_decompiler.extract_sounds(parsed_fx, audio_dir)
    for mp in sorted(audio_dir.glob("*")):
        if mp.is_file() and not mp.name.endswith(".meta"):
            swf_extract.write_audio_meta(mp, f"BVN/Audio/effects/{mp.name}")

    # 2. Render all EffectModel MovieClip timelines via RenderSwfBatch
    class_names = sorted({v["className"] for v in EFFECT_MODEL_DEFS.values()})
    fx_cache = cache_root / "effects"
    if fx_cache.exists():
        shutil.rmtree(fx_cache)
    fx_cache.mkdir(parents=True, exist_ok=True)

    spec_lines: list[str] = []
    clip_dirs: dict[str, Path] = {}
    for sym in class_names:
        cdir = fx_cache / sym
        clip_dirs[sym] = cdir
        spec_lines.append(f"SYM:{sym}:{cdir}")

    spec_path = fx_cache / "spec_effects.txt"
    spec_path.write_text("\n".join(spec_lines) + "\n", encoding="utf-8")
    subprocess.run(
        [swf_extract.JAVA_BIN, "-cp", cp, "RenderSwfBatch", "--extract-raw-sprites", str(effect_swf), str(spec_path)],
        check=True,
    )

    # 3. Pack all extracted VFX frames into shared atlases under Resources/BVN/Effects/
    out_fx_dir = unity_res / "Effects"
    if out_fx_dir.exists():
        shutil.rmtree(out_fx_dir)
    out_fx_dir.mkdir(parents=True, exist_ok=True)

    packed = _pack_multi_clips_shared_atlases(clip_dirs, out_fx_dir)
    for pg in packed["atlases"]:
        swf_extract.write_texture_meta(out_fx_dir / pg["file"], f"BVN/Effects/{pg['file']}")

    bundle = {
        "effects": EFFECT_MODEL_DEFS,
        "sounds": snd_res["bySymbol"],
        "atlases": packed["atlases"],
        "sprites": packed["sprites"],
        "clips": packed["clips"],
    }
    data_path = out_fx_dir / "data.json"
    data_path.write_text(json.dumps(bundle, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    swf_extract.write_text_asset_meta(data_path, "BVN/Effects/data.json")
    return {"sounds": len(snd_res["bySymbol"]), "clips": len(packed["clips"]), "atlases": len(packed["atlases"])}


def _find_bin_swf(ui_bin_dir: Path, prefix: str) -> Path | None:
    hits = sorted(ui_bin_dir.glob(f"{prefix}*"))
    return hits[0] if hits else None


def extract_ui_assets(
    root: Path,
    unity_res: Path,
    cache_root: Path,
    cp: str,
    ui_bin_dir: Path,
    ui_sounds_dir: Path,
) -> dict[str, Any]:
    """Extract official Flash UI images/panels/digits/banners, movelist, mob_ui/win_ui, and UI SFX."""
    out_ui = unity_res / "UI"
    if out_ui.exists():
        shutil.rmtree(out_ui)
    out_ui.mkdir(parents=True, exist_ok=True)
    ui_cache = cache_root / "ui"
    if ui_cache.exists():
        shutil.rmtree(ui_cache)
    ui_cache.mkdir(parents=True, exist_ok=True)

    extracted_files: list[str] = []

    # 1. Copy official movelist.jpg and setting_joy.png from CORE_KernelLogic/assets
    core_assets = root / "source/upstream/CORE_KernelLogic/assets"
    for fname, dst_name in (("movelist.jpg", "movelist.jpg"), ("setting_joy.png", "setting_joy.png")):
        src = core_assets / fname
        if src.exists():
            dst = out_ui / dst_name
            shutil.copy2(src, dst)
            swf_extract.write_texture_meta(dst, f"BVN/UI/{dst_name}", is_sprite=True)
            extracted_files.append(dst_name)

    # 2. Unpack mob_ui.swf and win_ui.swf bitmaps using our custom SWF decompiler
    mob_swf_path = root / "source/tag-assets/shared/lib/swf/mob_ui.swf"
    if mob_swf_path.exists():
        mob_swf = swf_decompiler.parse_swf(mob_swf_path)
        mob_imgs = swf_decompiler.extract_images(mob_swf, out_ui / "mobile")
        for p in sorted((out_ui / "mobile").glob("*.png")):
            swf_extract.write_texture_meta(p, f"BVN/UI/mobile/{p.name}")
            extracted_files.append(f"mobile/{p.name}")

    win_swf_path = root / "source/tag-assets/shared/lib/swf/win_ui.swf"
    if win_swf_path.exists():
        win_swf = swf_decompiler.parse_swf(win_swf_path)
        nested = swf_decompiler.extract_nested_swfs(win_swf, ui_cache / "win_nested")
        for ninfo in nested:
            if ninfo["size"] > 50000:
                inner_swf = swf_decompiler.parse_swf(ninfo["file"])
                swf_decompiler.extract_images(inner_swf, out_ui / "win")
                for p in sorted((out_ui / "win").glob("*.png")):
                    swf_extract.write_texture_meta(p, f"BVN/UI/win/{p.name}")
                    extracted_files.append(f"win/{p.name}")

    # 3. Copy official UI & KO SFX from game-export/sounds
    if ui_sounds_dir.exists():
        out_ui_snd = unity_res / "Audio/ui"
        if out_ui_snd.exists():
            shutil.rmtree(out_ui_snd)
        out_ui_snd.mkdir(parents=True, exist_ok=True)
        for sp in sorted(ui_sounds_dir.glob("*.mp3")):
            # Normalize e.g. 2216_snd_ko.mp3 -> snd_ko.mp3
            name = sp.name
            if "_" in name and name.split("_", 1)[0].isdigit():
                name = name.split("_", 1)[1]
            dst = out_ui_snd / name
            shutil.copy2(sp, dst)
            swf_extract.write_audio_meta(dst, f"BVN/Audio/ui/{name}")

    # 4. Render crisp UI backgrounds, bars, win orbs, banners, and bitmap digits from Flash UI SWFs
    render_jobs: dict[Path, list[str]] = {}

    def add_job(swf_path: Path | None, line: str, rel_out: str) -> None:
        if swf_path is None or not swf_path.exists():
            return
        render_jobs.setdefault(swf_path, []).append(line)
        extracted_files.append(rel_out)

    title_swf = _find_bin_swf(ui_bin_dir, "2215_title_swf")
    add_job(title_swf, f"SYM:stg_title:50:{out_ui / 'title_cover_bg.png'}:STAGE", "title_cover_bg.png")
    add_job(title_swf, f"SYM:stg_title:menu+5:{out_ui / 'title_bg.png'}:STAGE:logo_mc", "title_bg.png")
    add_job(title_swf, f"SYM:title_fla.logomc_3:1:{out_ui / 'title_logo.png'}:TRIM", "title_logo.png")

    select_swf = _find_bin_swf(ui_bin_dir, "2210_select_swf")
    add_job(select_swf, f"SYM:stg_select:1:{out_ui / 'select_bg.png'}:STAGE", "select_bg.png")
    add_job(select_swf, f"SYM:selected_item_p1_mc:1:{out_ui / 'select_p1_cursor.png'}:TRIM", "select_p1_cursor.png")
    add_job(select_swf, f"SYM:selected_item_p2_mc:1:{out_ui / 'select_p2_cursor.png'}:TRIM", "select_p2_cursor.png")
    add_job(select_swf, f"SYM:select_item_mc:1:{out_ui / 'select_slot_idle.png'}:TRIM", "select_slot_idle.png")
    add_job(select_swf, f"SYM:select_item_mc:select:{out_ui / 'select_slot.png'}:TRIM", "select_slot.png")
    add_job(select_swf, f"SYM:slt_item_mc:1:{out_ui / 'select_chosen_slot.png'}:TRIM", "select_chosen_slot.png")
    add_job(select_swf, f"SYM:select_map_mc:1:{out_ui / 'select_map_frame.png'}:TRIM:ct", "select_map_frame.png")
    add_job(select_swf, f"SYM:select_map_txt_mc:1:{out_ui / 'select_map_title.png'}:TRIM", "select_map_title.png")

    setting_swf = _find_bin_swf(ui_bin_dir, "2211_setting_swf")
    add_job(setting_swf, f"SYM:stg_set_ui:1:{out_ui / 'setting_bg.png'}:STAGE", "setting_bg.png")
    add_job(setting_swf, f"SYM:keyset_mc:1:{out_ui / 'setting_keyset_bg.png'}:STAGE:keysmc", "setting_keyset_bg.png")
    add_job(setting_swf, f"SYM:key_set_dialog_mc:1:{out_ui / 'setting_key_dialog.png'}:TRIM:ct_keyname,ct_msg,txt", "setting_key_dialog.png")
    add_job(setting_swf, f"SYM:txt_arrow_mc:1:{out_ui / 'setting_arrow.png'}:TRIM", "setting_arrow.png")

    howtoplay_swf = _find_bin_swf(ui_bin_dir, "228_howtoplay_swf")
    add_job(howtoplay_swf, f"SYM:movie_howtoplay:200:{out_ui / 'howtoplay_bg.png'}:STAGE:skip_btn", "howtoplay_bg.png")

    loading_swf = _find_bin_swf(ui_bin_dir, "229_loading_swf")
    add_job(loading_swf, f"SYM:winner_stg_mc:5:{out_ui / 'winner_bg.png'}:STAGE", "winner_bg.png")
    add_job(loading_swf, f"SYM:loading_cover_mc:1:{out_ui / 'loading_cover_bg.png'}:STAGE:bar", "loading_cover_bg.png")
    add_job(loading_swf, f"SYM:loading_fight_mc:1:{out_ui / 'loading_fight_bg.png'}:STAGE:sltui", "loading_fight_bg.png")
    add_job(loading_swf, f"SYM:loading_select_ui_mc:1:{out_ui / 'loading_select_ui.png'}:TRIM", "loading_select_ui.png")
    add_job(loading_swf, f"SYM:seltwzmc:1:{out_ui / 'loading_order_1.png'}:TRIM", "loading_order_1.png")
    add_job(loading_swf, f"SYM:seltwzmc:2:{out_ui / 'loading_order_2.png'}:TRIM", "loading_order_2.png")
    add_job(loading_swf, f"SYM:seltwzmc:3:{out_ui / 'loading_order_3.png'}:TRIM", "loading_order_3.png")
    add_job(loading_swf, f"SYM:seltwzmc:4:{out_ui / 'loading_order_assist.png'}:TRIM", "loading_order_assist.png")
    add_job(loading_swf, f"SYM:select_arrow_mc_1:1:{out_ui / 'loading_arrow_p1.png'}:TRIM", "loading_arrow_p1.png")
    add_job(loading_swf, f"SYM:select_arrow_mc_2:1:{out_ui / 'loading_arrow_p2.png'}:TRIM", "loading_arrow_p2.png")
    add_job(loading_swf, f"SYM:loadingbar_mc:1:{out_ui / 'loading_bar_frame.png'}:TRIM:bar,txt", "loading_bar_frame.png")

    gameover_swf = _find_bin_swf(ui_bin_dir, "227_gameover_swf")
    add_job(gameover_swf, f"SYM:stg_gameover_mc:50:{out_ui / 'continue_bg.png'}:STAGE:btn_back,btn_no,btn_yes,ct_char,ct_score", "continue_bg.png")
    add_job(gameover_swf, f"SYM:stg_gameover_mc:gameover:{out_ui / 'gameover_bg.png'}:STAGE", "gameover_bg.png")

    common_swf = _find_bin_swf(ui_bin_dir, "225_common_ui_swf")
    add_job(common_swf, f"SYM:select_arrow_mc:1:{out_ui / 'select_arrow.png'}:TRIM", "select_arrow.png")
    add_job(common_swf, f"SYM:logo_movie:35:{out_ui / 'logo_5dplay.png'}:STAGE", "logo_5dplay.png")
    add_job(common_swf, f"SYM:common_ui_fla.wzimg_bgimg_5:1:{out_ui / 'menu_btn_bg.png'}:TRIM", "menu_btn_bg.png")
    add_job(common_swf, f"SYM:common_ui_fla.wzimg_bgimg_5:2:{out_ui / 'menu_btn_active_bg.png'}:TRIM", "menu_btn_active_bg.png")
    add_job(common_swf, f"SYM:mc_congratulations:45:{out_ui / 'congratulations_bg.png'}:STAGE", "congratulations_bg.png")
    add_job(common_swf, f"SYM:mc_win_all:1:{out_ui / 'win_all_banner.png'}:TRIM", "win_all_banner.png")
    add_job(common_swf, f"SYM:trans_mc:26:{out_ui / 'trans_wipe.png'}:STAGE", "trans_wipe.png")

    fight_swf = _find_bin_swf(ui_bin_dir, "226_fight_swf")
    add_job(fight_swf, f"SYM:hpbar_mc:fadin_fin:{out_ui / 'fight_hpbar.png'}:TRIM:bar,redbar,wuxian,scoremc,energy1,energy2,win_p1,win_p2", "fight_hpbar.png")
    add_job(fight_swf, f"CID:131:1:{out_ui / 'fight_timer_inf.png'}:TRIM", "fight_timer_inf.png")
    add_job(fight_swf, f"CID:109:1:{out_ui / 'fight_hp_fill.png'}:TRIM", "fight_hp_fill.png")
    add_job(fight_swf, f"CID:106:1:{out_ui / 'fight_hp_red.png'}:TRIM", "fight_hp_red.png")
    add_job(fight_swf, f"SYM:energybar_barmc:1:{out_ui / 'fight_energy_bg.png'}:TRIM:bar", "fight_energy_bg.png")
    add_job(fight_swf, f"SYM:fight_fla.energybar_bar_8:1:{out_ui / 'fight_energy_fill.png'}:TRIM", "fight_energy_fill.png")
    add_job(fight_swf, f"SYM:fight_fla.energybar_bar_8:2:{out_ui / 'fight_energy_fill_overload.png'}:TRIM", "fight_energy_fill_overload.png")
    add_job(fight_swf, f"SYM:fight_fla.energybar_txt_mc_3:1:{out_ui / 'fight_energy_label_bleach.png'}:TRIM", "fight_energy_label_bleach.png")
    add_job(fight_swf, f"SYM:fight_fla.energybar_txt_mc_3:2:{out_ui / 'fight_energy_label_naruto.png'}:TRIM", "fight_energy_label_naruto.png")
    add_job(fight_swf, f"SYM:qbar_barmc:1:{out_ui / 'fight_qbar_barframe.png'}:TRIM:bar,txtmc", "fight_qbar_barframe.png")
    add_job(fight_swf, f"SYM:qbar_fzqi_mc:1:{out_ui / 'fight_qbar_fzframe.png'}:TRIM:barmc", "fight_qbar_fzframe.png")
    add_job(fight_swf, f"SYM:qbar_facemc:1:{out_ui / 'fight_qbar_faceframe.png'}:TRIM", "fight_qbar_faceframe.png")
    add_job(fight_swf, f"CID:62:1:{out_ui / 'fight_qbar_fzring.png'}:TRIM", "fight_qbar_fzring.png")
    add_job(fight_swf, f"CID:77:1:{out_ui / 'fight_qbar_ready.png'}:TRIM", "fight_qbar_ready.png")
    add_job(fight_swf, f"CID:35:1:{out_ui / 'fight_qi_fill_1.png'}:TRIM", "fight_qi_fill_1.png")
    add_job(fight_swf, f"CID:38:1:{out_ui / 'fight_qi_fill_2.png'}:TRIM", "fight_qi_fill_2.png")
    add_job(fight_swf, f"CID:41:1:{out_ui / 'fight_qi_fill_3.png'}:TRIM", "fight_qi_fill_3.png")
    add_job(fight_swf, f"CID:44:1:{out_ui / 'fight_qi_fill_4.png'}:TRIM", "fight_qi_fill_4.png")
    for q in range(4):
        add_job(fight_swf, f"SYM:fight_fla.qbar_txtmc_34:{q + 1}:{out_ui / f'fight_qi_num_{q}.png'}:TRIM", f"fight_qi_num_{q}.png")
    add_job(fight_swf, f"CID:28:1:{out_ui / 'fight_hits_label.png'}:TRIM", "fight_hits_label.png")
    add_job(fight_swf, f"SYM:fight_fla.winmc_bleach_22:in_bleach+10:{out_ui / 'fight_win_orb.png'}:TRIM", "fight_win_orb.png")
    add_job(fight_swf, f"SYM:fight_fla.winmc_bleach_22:20:{out_ui / 'fight_win_orb_bleach.png'}:TRIM", "fight_win_orb_bleach.png")
    add_job(fight_swf, f"SYM:fight_fla.winmc_bleach_22:40:{out_ui / 'fight_win_orb_naruto.png'}:TRIM", "fight_win_orb_naruto.png")
    for rnum, rframe in enumerate((17, 34, 51, 67, 82), start=1):
        add_job(fight_swf, f"SYM:fight_fla.round_num_mc_45:{rframe}:{out_ui / f'fight_round_{rnum}.png'}:TRIM", f"fight_round_{rnum}.png")
    add_job(fight_swf, f"SYM:bsface_mc:1:{out_ui / 'fight_bsface_frame.png'}:TRIM", "fight_bsface_frame.png")
    add_job(fight_swf, f"SYM:player_pos_p1:1:{out_ui / 'fight_pos_p1.png'}:TRIM", "fight_pos_p1.png")
    add_job(fight_swf, f"SYM:player_pos_p2:1:{out_ui / 'fight_pos_p2.png'}:TRIM", "fight_pos_p2.png")
    add_job(fight_swf, f"SYM:score_mc:1:{out_ui / 'fight_score_label.png'}:TRIM:ct", "fight_score_label.png")
    add_job(fight_swf, f"SYM:fight_fla.game_start_mc_44:start+18:{out_ui / 'fight_banner_ready.png'}:TRIM", "fight_banner_ready.png")
    add_job(fight_swf, f"SYM:fight_fla.game_start_mc_44:start_final+15:{out_ui / 'fight_banner_final.png'}:TRIM", "fight_banner_final.png")
    add_job(fight_swf, f"SYM:fight_fla.game_start_mc_44:fight+8:{out_ui / 'fight_banner_fight.png'}:TRIM", "fight_banner_fight.png")
    add_job(fight_swf, f"SYM:fight_fla.game_start_mc_44:ko+15:{out_ui / 'fight_banner_ko.png'}:TRIM", "fight_banner_ko.png")
    add_job(fight_swf, f"SYM:fight_fla.game_start_mc_44:timeover+15:{out_ui / 'fight_banner_timeover.png'}:TRIM", "fight_banner_timeover.png")
    add_job(fight_swf, f"SYM:fight_fla.game_start_mc_44:drawgame+15:{out_ui / 'fight_banner_draw.png'}:TRIM", "fight_banner_draw.png")
    add_job(fight_swf, f"SYM:fight_fla.game_start_mc_44:winner+15:{out_ui / 'fight_banner_winner.png'}:TRIM", "fight_banner_winner.png")
    for d in range(10):
        add_job(fight_swf, f"SYM:hits_num_mc:{d + 1}:{out_ui / f'fight_hits_num_{d}.png'}:TRIM", f"fight_hits_num_{d}.png")
        add_job(fight_swf, f"SYM:time_txtmc:{d + 1}:{out_ui / f'fight_time_num_{d}.png'}:TRIM", f"fight_time_num_{d}.png")

    for idx, (swf_p, lines) in enumerate(render_jobs.items()):
        sp = ui_cache / f"ui_spec_{idx}.txt"
        sp.write_text("\n".join(lines) + "\n", encoding="utf-8")
        subprocess.run(
            [swf_extract.JAVA_BIN, "-cp", cp, "RenderSwfBatch", "--render-frames", str(swf_p), str(sp)],
            check=True,
        )

    existing_assets: list[str] = []
    for p in sorted(out_ui.rglob("*")):
        if p.is_file() and not p.name.endswith(".meta") and p.suffix.lower() in (".png", ".jpg"):
            rel = p.relative_to(out_ui).as_posix()
            swf_extract.write_texture_meta(p, f"BVN/UI/{rel}")
            existing_assets.append(rel)

    manifest = {"assets": existing_assets}
    mf_path = out_ui / "manifest.json"
    mf_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    swf_extract.write_text_asset_meta(mf_path, "BVN/UI/manifest.json")
    return {"uiAssets": len(existing_assets)}


def main() -> None:
    parser = argparse.ArgumentParser(description="Extract Flash VFX, combat SFX, and official UI assets for Unity.")
    parser.add_argument("--effect-swf", type=Path, default=DEFAULT_EFFECT_SWF)
    parser.add_argument("--ui-bin-dir", type=Path, default=DEFAULT_UI_BIN_DIR)
    parser.add_argument("--ui-sounds-dir", type=Path, default=DEFAULT_UI_SOUNDS_DIR)
    parser.add_argument("--ui-only", action="store_true", help="Only re-extract official UI assets.")
    args = parser.parse_args()

    root = Path(__file__).resolve().parents[2]
    tools_bvn = root / "tools/bvn_import"
    unity_res = root / "unity/Assets/Resources/BVN"
    cache_root = root / "tools/.cache/extract_fx_ui"
    cp = swf_extract.ensure_java_compiled(tools_bvn)

    if not args.ui_only:
        fx_res = extract_effects(args.effect_swf, unity_res, cache_root, cp)
        print(f"[effects] clips={fx_res['clips']} atlases={fx_res['atlases']} sounds={fx_res['sounds']}")
    ui_res = extract_ui_assets(root, unity_res, cache_root, cp, args.ui_bin_dir, args.ui_sounds_dir)
    print(f"[ui] assets={ui_res['uiAssets']}")


if __name__ == "__main__":
    main()
