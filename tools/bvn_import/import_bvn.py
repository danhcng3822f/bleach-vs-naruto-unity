#!/usr/bin/env python3
"""Master BVN 3.7 -> Unity 6 asset & metadata importer.

By default:
- Imports ALL lightweight data for the full BVN 3.7 roster (71 fighter packs, 45 assists,
  20 maps): configs, localization, faces, map previews, all 22 BGMs, step SFX, and bitmap font.
- Extracts full SWF spritesheets/atlases, hitboxes, AI ranges, AS3 timeline ASTs, and
  embedded sounds for the curated starter roster (6 fighters, 4 assists, 4 maps).
- Supports ``--fighters``, ``--assists``, ``--maps``, ``--all``, and ``--force``.
"""

from __future__ import annotations

import argparse
import json
import shutil
from pathlib import Path
from typing import Any

import localization_en
import swf_extract


def _copy_if_different(src: Path, dst: Path) -> None:
    dst.parent.mkdir(parents=True, exist_ok=True)
    if dst.exists() and dst.stat().st_size == src.stat().st_size and int(dst.stat().st_mtime) == int(src.stat().st_mtime):
        return
    shutil.copy2(src, dst)


def import_lightweight_assets(root: Path) -> tuple[dict[str, Any], set[str], set[str], set[str]]:
    """Copy configs, localization, fonts, BGMs, SFX, faces, map previews and build catalog data."""
    upstream_cfg = root / "source/upstream/shared/assets/assets/config"
    tag_assets = root / "source/tag-assets/shared/assets/assets"
    unity_res = root / "unity/Assets/Resources/BVN"

    # 1. Config files -> Resources/BVN/Data/config/
    out_cfg = unity_res / "Data/config"
    out_cfg.mkdir(parents=True, exist_ok=True)
    for name in ("packs.json", "select.json", "mission.json", "language.json", "preload.json"):
        src = upstream_cfg / name
        if src.exists():
            dst = out_cfg / name
            _copy_if_different(src, dst)
            swf_extract.write_text_asset_meta(dst, f"BVN/Data/config/{name}")

    lang_dir = upstream_cfg / "language"
    if lang_dir.exists():
        for lp in sorted(lang_dir.glob("*.json")):
            dst = out_cfg / f"language_{lp.name}"
            _copy_if_different(lp, dst)
            swf_extract.write_text_asset_meta(dst, f"BVN/Data/config/{dst.name}")

    en_lang_path = out_cfg / "language_en.json"
    if en_lang_path.exists():
        swf_extract.write_text_asset_meta(en_lang_path, "BVN/Data/config/language_en.json")

    musou_dir = upstream_cfg / "musou/map1"
    if musou_dir.exists():
        out_musou = out_cfg / "musou"
        out_musou.mkdir(parents=True, exist_ok=True)
        for mp in sorted(musou_dir.glob("*.json")):
            dst = out_musou / mp.name
            _copy_if_different(mp, dst)
            swf_extract.write_text_asset_meta(dst, f"BVN/Data/config/musou/{mp.name}")

    # 2. Fonts -> Resources/BVN/Font/
    font_src = tag_assets / "font"
    font_dst = unity_res / "Font"
    if font_src.exists():
        font_dst.mkdir(parents=True, exist_ok=True)
        for fp in sorted(font_src.iterdir()):
            if fp.is_file():
                dst = font_dst / fp.name
                _copy_if_different(fp, dst)
                if fp.suffix.lower() == ".png":
                    swf_extract.write_texture_meta(dst, f"BVN/Font/{fp.name}")
                else:
                    swf_extract.write_text_asset_meta(dst, f"BVN/Font/{fp.name}")

    # 3. Audio (BGM + step sounds)
    bgm_src = tag_assets / "bgm"
    if bgm_src.exists():
        for bp in sorted(bgm_src.rglob("*.mp3")):
            rel = bp.relative_to(bgm_src)
            dst = unity_res / "Audio/bgm" / rel
            _copy_if_different(bp, dst)
            swf_extract.write_audio_meta(dst, f"BVN/Audio/bgm/{rel.as_posix()}")

    snd_src = tag_assets / "sounds"
    if snd_src.exists():
        for sp in sorted(snd_src.rglob("*.mp3")):
            rel = sp.relative_to(snd_src)
            dst = unity_res / "Audio/sounds" / rel
            _copy_if_different(sp, dst)
            swf_extract.write_audio_meta(dst, f"BVN/Audio/sounds/{rel.as_posix()}")

    # 4. Full catalog metadata + portraits + map previews
    packs_cfg = json.loads((upstream_cfg / "packs.json").read_text(encoding="utf-8"))
    fighter_packs: list[dict[str, Any]] = []
    assist_packs: list[dict[str, Any]] = []
    map_packs: list[dict[str, Any]] = []

    available_fighters: set[str] = set()
    available_assists: set[str] = set()
    available_maps: set[str] = set()

    for pack_id in packs_cfg.get("fighters", []):
        pdir = tag_assets / "packs/fighters" / pack_id
        meta_path = pdir / "meta.json"
        if not meta_path.exists():
            continue
        available_fighters.add(pack_id)
        meta = json.loads(meta_path.read_text(encoding="utf-8"))
        swf_rel = meta.get("file") or ""
        has_swf = bool(swf_rel) and (pdir / swf_rel).exists()
        if not has_swf:
            available_fighters.discard(pack_id)
        face_rel = meta.get("path", {}).get("face", "face/")
        face_dir = pdir / face_rel
        dst_face_dir = unity_res / "Faces/Fighters" / pack_id
        if face_dir.exists():
            dst_face_dir.mkdir(parents=True, exist_ok=True)
            for img in sorted(face_dir.glob("*.png")):
                dst = dst_face_dir / img.name
                _copy_if_different(img, dst)
                swf_extract.write_texture_meta(dst, f"BVN/Faces/Fighters/{pack_id}/{img.name}")

        zh = meta.get("language", {}).get("zh-CN", {})
        names = zh.get("name", {})
        says = zh.get("says", {})
        variants_out: list[dict[str, Any]] = []
        for v in meta.get("variants", []):
            vid = v["id"]
            zh_name = names.get(vid, vid)
            comic_t = int(v.get("comic_type", 0))
            variants_out.append({
                "id": vid,
                "pack": pack_id,
                "name": zh_name,
                "nameEn": localization_en.FIGHTER_NAMES_EN.get(vid, zh_name),
                "says": says.get(vid, []),
                "saysEn": localization_en.DEFAULT_WIN_QUOTES_EN.get(comic_t, []),
                "comicType": comic_t,
                "startFrame": int(v.get("start_frame", 1)),
                "faces": v.get("faces", {}),
                "bgm": v.get("bgm", {}),
                "hasWarning": bool(v.get("hasWarning", False)),
            })
        fighter_packs.append({
            "pack": pack_id,
            "file": meta.get("file") or "",
            "hasSwf": has_swf,
            "extracted": (unity_res / "Fighters" / pack_id / "data.json").exists(),
            "variants": variants_out,
        })

    for pack_id in packs_cfg.get("assists", []):
        pdir = tag_assets / "packs/assists" / pack_id
        meta_path = pdir / "meta.json"
        if not meta_path.exists():
            continue
        available_assists.add(pack_id)
        meta = json.loads(meta_path.read_text(encoding="utf-8"))
        swf_rel = meta.get("file") or ""
        has_swf = bool(swf_rel) and (pdir / swf_rel).exists()
        if not has_swf:
            available_assists.discard(pack_id)
        face_rel = meta.get("path", {}).get("face", "face/")
        face_dir = pdir / face_rel
        dst_face_dir = unity_res / "Faces/Assists" / pack_id
        if face_dir.exists():
            dst_face_dir.mkdir(parents=True, exist_ok=True)
            for img in sorted(face_dir.glob("*.png")):
                dst = dst_face_dir / img.name
                _copy_if_different(img, dst)
                swf_extract.write_texture_meta(dst, f"BVN/Faces/Assists/{pack_id}/{img.name}")

        zh = meta.get("language", {}).get("zh-CN", {})
        names = zh.get("name", {})
        variants_out = []
        for v in meta.get("variants", []):
            vid = v["id"]
            zh_name = names.get(vid, vid)
            variants_out.append({
                "id": vid,
                "pack": pack_id,
                "name": zh_name,
                "nameEn": localization_en.ASSIST_NAMES_EN.get(vid, zh_name),
                "comicType": int(v.get("comic_type", 0)),
                "faces": v.get("faces", {}),
                "hasWarning": bool(v.get("hasWarning", False)),
            })
        assist_packs.append({
            "pack": pack_id,
            "file": meta.get("file") or "",
            "hasSwf": has_swf,
            "extracted": (unity_res / "Assists" / pack_id / "data.json").exists(),
            "variants": variants_out,
        })

    for pack_id in packs_cfg.get("maps", []):
        pdir = tag_assets / "packs/maps" / pack_id
        meta_path = pdir / "meta.json"
        if not meta_path.exists():
            continue
        available_maps.add(pack_id)
        meta = json.loads(meta_path.read_text(encoding="utf-8"))
        swf_rel = meta.get("file") or ""
        has_swf = bool(swf_rel) and (pdir / swf_rel).exists()
        if not has_swf:
            available_maps.discard(pack_id)
        img_name = meta.get("img", f"{pack_id}.png")
        img_src = pdir / img_name
        if img_src.exists():
            dst_prev = unity_res / "Maps/Previews" / f"{pack_id}.png"
            _copy_if_different(img_src, dst_prev)
            swf_extract.write_texture_meta(dst_prev, f"BVN/Maps/Previews/{pack_id}.png")
        zh = meta.get("language", {}).get("zh-CN", {})
        mid = meta.get("id", pack_id)
        zh_name = zh.get("name", pack_id)
        map_packs.append({
            "pack": pack_id,
            "id": mid,
            "name": zh_name,
            "nameEn": localization_en.MAP_NAMES_EN.get(pack_id, localization_en.MAP_NAMES_EN.get(mid, zh_name)),
            "file": meta.get("file") or "",
            "hasSwf": has_swf,
            "bgm": meta.get("bgm", ""),
            "extracted": (unity_res / "Maps" / pack_id / "data.json").exists(),
        })

    catalog = {
        "fighters": fighter_packs,
        "assists": assist_packs,
        "maps": map_packs,
    }
    return catalog, available_fighters, available_assists, available_maps


def write_catalog(root: Path, catalog: dict[str, Any]) -> None:
    unity_res = root / "unity/Assets/Resources/BVN"
    for f in catalog["fighters"]:
        f["extracted"] = (unity_res / "Fighters" / f["pack"] / "data.json").exists()
    for a in catalog["assists"]:
        a["extracted"] = (unity_res / "Assists" / a["pack"] / "data.json").exists()
    for m in catalog["maps"]:
        m["extracted"] = (unity_res / "Maps" / m["pack"] / "data.json").exists()

    cat_path = unity_res / "Data/catalog.json"
    cat_path.parent.mkdir(parents=True, exist_ok=True)
    cat_path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2), encoding="utf-8")
    swf_extract.write_text_asset_meta(cat_path, "BVN/Data/catalog.json")


def main() -> None:
    parser = argparse.ArgumentParser(description="Import Bleach vs Naruto 3.7 assets for Unity 6.")
    parser.add_argument("--fighters", nargs="*", help="Fighter pack IDs to extract (defaults to curated starter roster).")
    parser.add_argument("--assists", nargs="*", help="Assist pack IDs to extract (defaults to curated starter roster).")
    parser.add_argument("--maps", nargs="*", help="Map pack IDs to extract (defaults to curated starter roster).")
    parser.add_argument("--all", action="store_true", help="Extract every fighter, assist, and map pack with an SWF in packs.json.")
    parser.add_argument("--force", action="store_true", help="Re-extract even if output data.json already exists.")
    parser.add_argument("--skip-fx-ui", action="store_true", help="Skip extracting effect.swf and Flash UI SWF skins.")
    parser.add_argument("--workers", type=int, default=2, help="Parallel worker count for SWF extraction (default 2).")
    parser.add_argument("--effect-swf", type=Path, default=None, help="Optional path to effect.swf.")
    parser.add_argument("--ui-bin-dir", type=Path, default=None, help="Optional path to extracted UI SWF directory.")
    parser.add_argument("--ui-sounds-dir", type=Path, default=None, help="Optional path to UI/KO MP3 sounds directory.")
    args = parser.parse_args()

    root = Path(__file__).resolve().parents[2]
    tools_dir = root / "tools/bvn_import"
    cache_root = root / "tools/.cache/extract"
    tag_assets = root / "source/tag-assets/shared/assets/assets"
    unity_res = root / "unity/Assets/Resources/BVN"

    catalog, avail_f, avail_a, avail_m = import_lightweight_assets(root)

    if args.all:
        req_f = sorted(avail_f)
        req_a = sorted(avail_a)
        req_m = sorted(avail_m)
    else:
        req_f = args.fighters if args.fighters is not None else list(swf_extract.STARTER_FIGHTERS)
        req_a = args.assists if args.assists is not None else list(swf_extract.STARTER_ASSISTS)
        req_m = args.maps if args.maps is not None else list(swf_extract.STARTER_MAPS)

    cp = swf_extract.ensure_java_compiled(tools_dir)

    from concurrent.futures import ThreadPoolExecutor

    workers = max(1, min(4, int(args.workers)))
    jobs_f: list[str] = []
    for fid in req_f:
        if fid not in avail_f:
            raise ValueError(f"Unknown or non-SWF fighter pack: {fid}")
        if not args.force and (unity_res / "Fighters" / fid / "data.json").exists():
            print(f"[skip fighter] {fid}", flush=True)
        else:
            jobs_f.append(fid)

    jobs_a: list[str] = []
    for aid in req_a:
        if aid not in avail_a:
            raise ValueError(f"Unknown or non-SWF assist pack: {aid}")
        if not args.force and (unity_res / "Assists" / aid / "data.json").exists():
            print(f"[skip assist] {aid}", flush=True)
        else:
            jobs_a.append(aid)

    jobs_m: list[str] = []
    for mid in req_m:
        if mid not in avail_m:
            raise ValueError(f"Unknown or non-SWF map pack: {mid}")
        if not args.force and (unity_res / "Maps" / mid / "data.json").exists():
            print(f"[skip map] {mid}", flush=True)
        else:
            jobs_m.append(mid)

    def _run_f(fid: str) -> None:
        res = swf_extract.extract_fighter_pack(fid, tag_assets / "packs/fighters" / fid, unity_res, cache_root, cp)
        print(f"[fighter] {fid}: variants={res['variants']} mcs={res['mcs']} children={res['children']} sounds={res['sounds']}", flush=True)

    def _run_a(aid: str) -> None:
        res = swf_extract.extract_assist_pack(aid, tag_assets / "packs/assists" / aid, unity_res, cache_root, cp)
        print(f"[assist] {aid}: children={res['children']} sounds={res['sounds']}", flush=True)

    def _run_m(mid: str) -> None:
        res = swf_extract.extract_map_pack(mid, tag_assets / "packs/maps" / mid, unity_res, cp)
        print(f"[map] {mid}: layers={res['layers']} floors={res['floors']}", flush=True)

    errors: list[tuple[str, str]] = []
    with ThreadPoolExecutor(max_workers=workers) as pool:
        named_futs = [(f"fighter:{fid}", pool.submit(_run_f, fid)) for fid in jobs_f]
        named_futs += [(f"assist:{aid}", pool.submit(_run_a, aid)) for aid in jobs_a]
        named_futs += [(f"map:{mid}", pool.submit(_run_m, mid)) for mid in jobs_m]
        for label, fut in named_futs:
            try:
                fut.result()
            except Exception as exc:
                msg = f"{type(exc).__name__}: {exc}"
                print(f"[ERROR {label}] {msg}", flush=True)
                errors.append((label, msg))

    if not args.skip_fx_ui:
        import extract_effects_and_ui

        fx_swf = args.effect_swf or extract_effects_and_ui.DEFAULT_EFFECT_SWF
        ui_bin = args.ui_bin_dir or extract_effects_and_ui.DEFAULT_UI_BIN_DIR
        ui_snd = args.ui_sounds_dir or extract_effects_and_ui.DEFAULT_UI_SOUNDS_DIR
        if fx_swf.exists() and (args.force or not (unity_res / "Effects/data.json").exists()):
            fx_res = extract_effects_and_ui.extract_effects(fx_swf, unity_res, cache_root / "fx", cp)
            print(f"[effects] clips={fx_res['clips']} atlases={fx_res['atlases']} sounds={fx_res['sounds']}")
        if ui_bin.exists() and (args.force or not (unity_res / "UI/manifest.json").exists()):
            ui_res = extract_effects_and_ui.extract_ui_assets(root, unity_res, cache_root / "ui", cp, ui_bin, ui_snd)
            print(f"[ui] assets={ui_res['uiAssets']}")

    write_catalog(root, catalog)
    print(f"Catalog updated: fighters={len(catalog['fighters'])}, assists={len(catalog['assists'])}, maps={len(catalog['maps'])}")
    if errors:
        print(f"Completed with {len(errors)} error(s):", flush=True)
        for label, msg in errors:
            print(f"  - {label}: {msg}", flush=True)
        raise SystemExit(1)


if __name__ == "__main__":
    main()
