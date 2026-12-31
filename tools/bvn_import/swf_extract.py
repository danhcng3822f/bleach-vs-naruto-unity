"""SWF + AS3 + metadata extraction helpers for Bleach vs Naruto 3.7 -> Unity."""

from __future__ import annotations

import json
import os
import re
import shutil
import subprocess
import uuid
from pathlib import Path
from typing import Any

import as3_timeline
from pack_atlas import pack_frames_directory

JAVA_BIN = "/home/danhluong/jdk17/bin/java"
JAVAC_BIN = "/home/danhluong/jdk17/bin/javac"
JAVA_MEM_FLAG = "-Xmx768m"
FFDEC_DIR = Path("/home/danhluong/Workspace/DecompilerSWF-Tool/tools/ffdec")
FFDEC_JAR = FFDEC_DIR / "ffdec.jar"

STARTER_FIGHTERS = ["ichigo", "naruto", "sasuke", "rukia", "byakuya", "kakashi"]
STARTER_ASSISTS = ["kon", "naruto", "sakura", "yoruichi"]
STARTER_MAPS = ["xianshi", "muyecun", "shuangji", "pubu"]

UnityMetaNamespace = uuid.UUID("7e45f12c-84a9-4a1d-b0f5-37000b700001")


def deterministic_guid(key: str) -> str:
    """Return a deterministic 32-char lowercase hex GUID for Unity .meta files."""
    return uuid.uuid5(UnityMetaNamespace, key).hex


def write_texture_meta(
    png_path: Path,
    rel_key: str,
    *,
    is_sprite: bool = True,
    ppu: float = 1.0,
    filter_mode: int = 1,
    max_size: int = 2048,
) -> None:
    """Write a Unity TextureImporter .meta file paired with ``png_path``."""
    meta_path = Path(str(png_path) + ".meta")
    guid = deterministic_guid(rel_key)
    tex_type = 8 if is_sprite else 0
    sprite_mode = 1 if is_sprite else 0
    content = f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 1
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: {max_size}
  textureSettings:
    serializedVersion: 2
    filterMode: {filter_mode}
    aniso: 1
    mipBias: -100
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: {sprite_mode}
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: {ppu:g}
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 0
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: {tex_type}
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: {max_size}
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSettings: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    physicsShape: []
    bones: []
    spriteID: 
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""
    meta_path.write_text(content, encoding="utf-8")


def write_text_asset_meta(file_path: Path, rel_key: str) -> None:
    """Write a deterministic DefaultImporter/TextScriptImporter .meta file."""
    meta_path = Path(str(file_path) + ".meta")
    guid = deterministic_guid(rel_key)
    meta_path.write_text(
        f"""fileFormatVersion: 2
guid: {guid}
TextScriptImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
""",
        encoding="utf-8",
    )


def write_audio_meta(audio_path: Path, rel_key: str) -> None:
    """Write a deterministic AudioImporter .meta file."""
    meta_path = Path(str(audio_path) + ".meta")
    guid = deterministic_guid(rel_key)
    meta_path.write_text(
        f"""fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 6
  defaultSettings:
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 1
    quality: 1
    conversionMode: 0
  platformSettingOverrides: {{}}
  forceToMono: 0
  normalize: 1
  preloadAudioData: 1
  loadInBackground: 0
  ambisonic: 0
  3D: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
""",
        encoding="utf-8",
    )


def ensure_java_compiled(tools_dir: Path) -> str:
    """Compile RenderSwfBatch.java if needed and return the Java classpath."""
    cp = f"{tools_dir}:{FFDEC_JAR}:{FFDEC_DIR / 'lib' / '*'}"
    java_src = tools_dir / "RenderSwfBatch.java"
    class_file = tools_dir / "RenderSwfBatch.class"
    if not class_file.exists() or class_file.stat().st_mtime < java_src.stat().st_mtime:
        subprocess.run([JAVAC_BIN, "-cp", cp, str(java_src)], check=True)
    return cp


def run_ffdec_cli(args: list[str], timeout_sec: int = 90) -> None:
    """Run ffdec.jar CLI non-interactively (-onerror ignore, DEVNULL stdin) with a hard SIGKILL timeout."""
    proc = subprocess.Popen(
        [JAVA_BIN, JAVA_MEM_FLAG, "-jar", str(FFDEC_JAR), "-onerror", "ignore", *args],
        stdin=subprocess.DEVNULL,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
        errors="replace",
    )
    try:
        stdout, stderr = proc.communicate(timeout=timeout_sec)
    except subprocess.TimeoutExpired:
        proc.kill()
        proc.communicate()
        raise RuntimeError(f"ffdec timed out after {timeout_sec}s: {' '.join(args)}")
    if proc.returncode != 0:
        raise RuntimeError(f"ffdec {' '.join(args)} failed ({proc.returncode}):\n{stderr}\n{stdout}")


def _find_as_by_symbol_id(scripts_dir: Path) -> dict[int, Path]:
    """Map FFDec ``[Embed(..., symbol="symbol<N>")]`` IDs to real non-decoy ``.as`` paths."""
    mapping: dict[int, Path] = {}
    embed_re = re.compile(r'symbol="symbol(\d+)"')
    for p in scripts_dir.rglob("*.as"):
        if "§" in p.name or "invalid_utf8" in p.name:
            continue
        text = p.read_text(encoding="utf-8", errors="ignore")
        m = embed_re.search(text)
        if m:
            mapping[int(m.group(1))] = p
    return mapping


def _collect_spawn_names(timeline_ast: dict[int, list[dict[str, Any]]]) -> set[str]:
    """Collect every ``fire(...)`` and ``addAttacker(...)`` child MovieClip name in ASTs."""
    names: set[str] = set()

    def _walk(node: Any) -> None:
        if isinstance(node, list):
            for x in node:
                _walk(x)
        elif isinstance(node, dict):
            if node.get("type") == "call":
                callee = node.get("callee", {})
                prop = callee.get("property") if isinstance(callee, dict) else None
                if prop in ("fire", "addAttacker"):
                    args = node.get("args", [])
                    if args and args[0].get("type") == "literal" and isinstance(args[0].get("value"), str):
                        names.add(args[0]["value"])
            for v in node.values():
                _walk(v)

    for stmts in timeline_ast.values():
        _walk(stmts)
    return names


def _export_swf_sounds(
    swf_path: Path,
    inspect_data: dict[str, Any],
    cache_snd_dir: Path,
    out_audio_dir: Path,
    rel_prefix: str,
) -> tuple[dict[str, str], dict[str, str]]:
    """Export embedded SWF sounds and map both charId -> resourceName and symbolName -> resourceName."""
    if cache_snd_dir.exists():
        shutil.rmtree(cache_snd_dir)
    cache_snd_dir.mkdir(parents=True, exist_ok=True)
    run_ffdec_cli(["-export", "sound", str(cache_snd_dir), str(swf_path)])

    symbols: dict[str, int] = inspect_data.get("symbols", {})
    cid_to_sym = {int(cid): name for name, cid in symbols.items()}

    out_audio_dir.mkdir(parents=True, exist_ok=True)
    cid_map: dict[str, str] = {}
    sym_map: dict[str, str] = {}

    for p in sorted(cache_snd_dir.iterdir()):
        if not p.is_file() or p.stat().st_size <= 64 or p.name.startswith("-1"):
            continue
        stem = p.stem
        ext = p.suffix.lower()
        if stem.isdigit():
            cid = int(stem)
            dst_name = f"snd_{cid}{ext}"
            dst = out_audio_dir / dst_name
            shutil.copy2(p, dst)
            write_audio_meta(dst, f"{rel_prefix}/{dst_name}")
            cid_map[str(cid)] = f"snd_{cid}"
            if cid in cid_to_sym:
                sym_map[cid_to_sym[cid]] = f"snd_{cid}"
        else:
            m = re.match(r"^\d+_(.+)$", stem)
            sym_name = m.group(1) if m else stem
            safe_name = re.sub(r"[^A-Za-z0-9_.-]+", "_", sym_name)
            dst_name = f"{safe_name}{ext}"
            dst = out_audio_dir / dst_name
            shutil.copy2(p, dst)
            write_audio_meta(dst, f"{rel_prefix}/{dst_name}")
            sym_map[sym_name] = safe_name
            if sym_name in symbols:
                cid_map[str(symbols[sym_name])] = safe_name

    return cid_map, sym_map


def _compact_timeline_ast(timeline_ast: dict[int, list[dict[str, Any]]]) -> dict[str, Any]:
    return {str(k): v for k, v in sorted(timeline_ast.items())}


def extract_fighter_pack(
    pack_id: str,
    pack_dir: Path,
    unity_res: Path,
    cache_root: Path,
    cp: str,
) -> dict[str, Any]:
    """Extract a full fighter pack (all variants, atlases, child attackers/bullets, ASTs, sounds, bsfaces)."""
    meta = json.loads((pack_dir / "meta.json").read_text(encoding="utf-8"))
    swf_path = pack_dir / meta["file"]
    pack_cache = cache_root / "fighters" / pack_id
    pack_cache.mkdir(parents=True, exist_ok=True)

    inspect_json = pack_cache / "inspect.json"
    subprocess.run(
        [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--inspect", str(swf_path), str(inspect_json)],
        check=True,
    )
    inspect_data = json.loads(inspect_json.read_text(encoding="utf-8"))

    scripts_dir = pack_cache / "scripts"
    if scripts_dir.exists():
        shutil.rmtree(scripts_dir)
    run_ffdec_cli(["-export", "script", str(scripts_dir), str(swf_path)])

    symbol_as = _find_as_by_symbol_id(scripts_dir / "scripts")
    main_mc_id = int(inspect_data["mainMcId"])
    main_mc_as_path = symbol_as.get(main_mc_id) or (scripts_dir / "scripts" / "main_mc.as")
    main_mc_variants = as3_timeline.parse_main_mc_fighter(main_mc_as_path.read_text(encoding="utf-8", errors="ignore"))

    out_pack_dir = unity_res / "Fighters" / pack_id
    out_pack_dir.mkdir(parents=True, exist_ok=True)

    # Export embedded sounds & bsfaces
    snd_cid_map, snd_sym_map = _export_swf_sounds(
        swf_path,
        inspect_data,
        pack_cache / "sounds",
        out_pack_dir / "Audio",
        f"BVN/Fighters/{pack_id}/Audio",
    )
    bsface_dir = out_pack_dir / "BsFaces"
    subprocess.run(
        [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--export-bsfaces", str(swf_path), str(bsface_dir)],
        check=True,
    )
    bsfaces_list = json.loads((bsface_dir / "bsfaces.json").read_text(encoding="utf-8"))
    for bf in bsfaces_list:
        bf_path = bsface_dir / f"{bf}.png"
        if bf_path.exists():
            write_texture_meta(bf_path, f"BVN/Fighters/{pack_id}/BsFaces/{bf}.png")
    (bsface_dir / "bsfaces.json").unlink(missing_ok=True)

    # Determine unique mc characterIds needed by variants and any extra main_mc form frames
    main_frames = inspect_data["mainMcFrames"]
    mc_ids_needed: list[int] = []
    variant_configs: list[dict[str, Any]] = []
    frame_forms: dict[str, Any] = {}

    for v in meta.get("variants", []):
        vid = v["id"]
        sf = int(v.get("start_frame", 1))
        main_frame_1based = sf + 1
        frame_entry = next((x for x in main_frames if x["frame"] == main_frame_1based and int(x["mc"]) > 0), None)
        if frame_entry is None:
            # Handle legacy meta.json start_frame mismatches (e.g. byakuya_old lists start_frame=2 on a 2-frame main_mc).
            valid_frames = [x for x in main_frames if int(x["mc"]) > 0]
            if valid_frames:
                frame_entry = valid_frames[-1]
                main_frame_1based = int(frame_entry["frame"])
                sf = main_frame_1based - 1
            else:
                raise RuntimeError(f"Could not find mc placement in main_mc frame {main_frame_1based} for {pack_id}/{vid}")
        mc_cid = int(frame_entry["mc"])
        if mc_cid not in mc_ids_needed:
            mc_ids_needed.append(mc_cid)

        mc_meta = main_mc_variants.get(main_frame_1based, {})
        variant_configs.append({
            "id": vid,
            "startFrame": sf,
            "mcId": mc_cid,
            "comicType": int(v.get("comic_type", 0)),
            "props": mc_meta.get("props", {}),
            "hits": mc_meta.get("hits", {}),
            "bishaFaces": mc_meta.get("bishaFaces", {}),
            "sounds": mc_meta.get("sounds", {}),
            "extraStmts": mc_meta.get("extraStmts", []),
        })

    for fr in main_frames:
        fnum = int(fr["frame"])
        f_mc_cid = int(fr["mc"])
        if f_mc_cid <= 0:
            continue
        if f_mc_cid not in mc_ids_needed:
            mc_ids_needed.append(f_mc_cid)
        mc_meta = main_mc_variants.get(fnum, {})
        frame_forms[str(fnum)] = {
            "frame": fnum,
            "mcId": f_mc_cid,
            "props": mc_meta.get("props", {}),
            "hits": mc_meta.get("hits", {}),
            "bishaFaces": mc_meta.get("bishaFaces", {}),
            "sounds": mc_meta.get("sounds", {}),
            "extraStmts": mc_meta.get("extraStmts", []),
        }

    # Parse timeline AS3 for each unique mc and gather spawned child names
    mc_scripts: dict[int, dict[int, list[dict[str, Any]]]] = {}
    mc_spawns: dict[int, set[str]] = {}
    for mc_cid in mc_ids_needed:
        as_file = symbol_as.get(mc_cid)
        if as_file is not None:
            tl_ast = as3_timeline.parse_sprite_timeline_scripts(as_file.read_text(encoding="utf-8", errors="ignore"))
        else:
            tl_ast = {}
        mc_scripts[mc_cid] = tl_ast
        mc_spawns[mc_cid] = _collect_spawn_names(tl_ast)

    # First pass: extract main fighter mc timelines (stripping & tracking spawned children)
    spec_lines: list[str] = []
    all_spawns = sorted({name for s in mc_spawns.values() for name in s})
    if all_spawns:
        spec_lines.append("HIDE:" + ",".join(all_spawns))
    for mc_cid in mc_ids_needed:
        mc_cache_dir = pack_cache / f"mc_{mc_cid}"
        if mc_cache_dir.exists():
            shutil.rmtree(mc_cache_dir)
        track = ",".join(sorted(mc_spawns[mc_cid]))
        spec_lines.append(f"SPRITE:{mc_cid}:{mc_cache_dir}:{track}:0")

    spec1 = pack_cache / "spec_main.txt"
    spec1.write_text("\n".join(spec_lines) + "\n", encoding="utf-8")
    subprocess.run(
        [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--extract-sprites", str(swf_path), str(spec1)],
        check=True,
    )

    # Pack atlases for each mc + gather unique child sprite IDs to extract in pass 2
    mc_bundle: dict[str, Any] = {}
    child_jobs: dict[int, tuple[str, Path]] = {}  # cid -> (child_name, cache_dir)

    for mc_cid in mc_ids_needed:
        mc_cache_dir = pack_cache / f"mc_{mc_cid}"
        meta_path = mc_cache_dir / "metadata.json"
        out_mc_dir = out_pack_dir / f"mc_{mc_cid}"
        if out_mc_dir.exists():
            shutil.rmtree(out_mc_dir)
        out_mc_dir.mkdir(parents=True, exist_ok=True)
        pack_res = pack_frames_directory(mc_cache_dir / "frames", meta_path, out_mc_dir)
        for pg in pack_res["pages"]:
            write_texture_meta(out_mc_dir / pg["file"], f"BVN/Fighters/{pack_id}/mc_{mc_cid}/{pg['file']}")

        mc_meta_data = json.loads(meta_path.read_text(encoding="utf-8"))
        mc_meta_data["scripts"] = _compact_timeline_ast(mc_scripts[mc_cid])
        discovered = mc_meta_data.get("discoveredChildren", {})
        for cname, ccid in discovered.items():
            if cname == "AImain":
                continue
            ccid_int = int(ccid)
            if ccid_int > 0 and ccid_int not in child_jobs:
                child_jobs[ccid_int] = (cname, pack_cache / f"child_{ccid_int}")
        mc_bundle[str(mc_cid)] = mc_meta_data

    # Second pass: extract unique child bullet/attacker sprites
    children_bundle: dict[str, Any] = {}
    if child_jobs:
        spec2_lines: list[str] = []
        for ccid, (cname, c_cache) in sorted(child_jobs.items()):
            if c_cache.exists():
                shutil.rmtree(c_cache)
            # Track nested spawns inside attackers too (rare, e.g., multi-part)
            nested_track = ""
            if ccid in symbol_as:
                c_ast = as3_timeline.parse_sprite_timeline_scripts(symbol_as[ccid].read_text(encoding="utf-8", errors="ignore"))
                nested = _collect_spawn_names(c_ast)
                if nested:
                    nested_track = ",".join(sorted(nested))
            spec2_lines.append(f"SPRITE:{ccid}:{c_cache}:{nested_track}:1")
        spec2 = pack_cache / "spec_children.txt"
        spec2.write_text("\n".join(spec2_lines) + "\n", encoding="utf-8")
        subprocess.run(
            [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--extract-sprites", str(swf_path), str(spec2)],
            check=True,
        )

        for ccid, (cname, c_cache) in sorted(child_jobs.items()):
            out_child_dir = out_pack_dir / f"child_{ccid}"
            if out_child_dir.exists():
                shutil.rmtree(out_child_dir)
            out_child_dir.mkdir(parents=True, exist_ok=True)
            c_meta_path = c_cache / "metadata.json"
            pack_res = pack_frames_directory(c_cache / "frames", c_meta_path, out_child_dir)
            for pg in pack_res["pages"]:
                write_texture_meta(out_child_dir / pg["file"], f"BVN/Fighters/{pack_id}/child_{ccid}/{pg['file']}")
            c_meta_data = json.loads(c_meta_path.read_text(encoding="utf-8"))
            if ccid in symbol_as:
                c_ast = as3_timeline.parse_sprite_timeline_scripts(symbol_as[ccid].read_text(encoding="utf-8", errors="ignore"))
                c_meta_data["scripts"] = _compact_timeline_ast(c_ast)
            else:
                c_meta_data["scripts"] = {}
            children_bundle[str(ccid)] = c_meta_data

    fighter_bundle = {
        "pack": pack_id,
        "variants": variant_configs,
        "frameForms": frame_forms,
        "mcs": mc_bundle,
        "children": children_bundle,
        "soundCids": snd_cid_map,
        "soundSymbols": snd_sym_map,
        "bsfaces": bsfaces_list,
    }
    data_path = out_pack_dir / "data.json"
    data_path.write_text(json.dumps(fighter_bundle, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    write_text_asset_meta(data_path, f"BVN/Fighters/{pack_id}/data.json")
    return {
        "pack": pack_id,
        "variants": [v["id"] for v in variant_configs],
        "mcs": len(mc_bundle),
        "children": len(children_bundle),
        "sounds": len(snd_cid_map),
    }


def extract_assist_pack(
    pack_id: str,
    pack_dir: Path,
    unity_res: Path,
    cache_root: Path,
    cp: str,
) -> dict[str, Any]:
    """Extract an assist pack (``main_mc`` timeline + child attackers + sounds)."""
    meta = json.loads((pack_dir / "meta.json").read_text(encoding="utf-8"))
    swf_path = pack_dir / meta["file"]
    pack_cache = cache_root / "assists" / pack_id
    pack_cache.mkdir(parents=True, exist_ok=True)

    inspect_json = pack_cache / "inspect.json"
    subprocess.run(
        [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--inspect", str(swf_path), str(inspect_json)],
        check=True,
    )
    inspect_data = json.loads(inspect_json.read_text(encoding="utf-8"))

    scripts_dir = pack_cache / "scripts"
    if scripts_dir.exists():
        shutil.rmtree(scripts_dir)
    run_ffdec_cli(["-export", "script", str(scripts_dir), str(swf_path)])

    symbol_as = _find_as_by_symbol_id(scripts_dir / "scripts")
    main_mc_id = int(inspect_data["mainMcId"])
    main_mc_as_path = symbol_as.get(main_mc_id) or (scripts_dir / "scripts" / "main_mc.as")
    parsed_assist = as3_timeline.parse_main_mc_assist(main_mc_as_path.read_text(encoding="utf-8", errors="ignore"))
    spawns = _collect_spawn_names(parsed_assist["timeline"])

    out_pack_dir = unity_res / "Assists" / pack_id
    out_pack_dir.mkdir(parents=True, exist_ok=True)
    snd_cid_map, snd_sym_map = _export_swf_sounds(
        swf_path,
        inspect_data,
        pack_cache / "sounds",
        out_pack_dir / "Audio",
        f"BVN/Assists/{pack_id}/Audio",
    )

    spec_lines: list[str] = []
    if spawns:
        spec_lines.append("HIDE:" + ",".join(sorted(spawns)))
    main_cache = pack_cache / "main"
    if main_cache.exists():
        shutil.rmtree(main_cache)
    spec_lines.append(f"SPRITE:{main_mc_id}:{main_cache}:{','.join(sorted(spawns))}:0")
    spec1 = pack_cache / "spec_main.txt"
    spec1.write_text("\n".join(spec_lines) + "\n", encoding="utf-8")
    subprocess.run(
        [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--extract-sprites", str(swf_path), str(spec1)],
        check=True,
    )

    out_main_dir = out_pack_dir / "main"
    if out_main_dir.exists():
        shutil.rmtree(out_main_dir)
    out_main_dir.mkdir(parents=True, exist_ok=True)
    meta_path = main_cache / "metadata.json"
    pack_res = pack_frames_directory(main_cache / "frames", meta_path, out_main_dir)
    for pg in pack_res["pages"]:
        write_texture_meta(out_main_dir / pg["file"], f"BVN/Assists/{pack_id}/main/{pg['file']}")
    main_meta_data = json.loads(meta_path.read_text(encoding="utf-8"))
    main_meta_data["scripts"] = _compact_timeline_ast(parsed_assist["timeline"])

    children_bundle: dict[str, Any] = {}
    child_jobs: dict[int, tuple[str, Path]] = {}
    for cname, ccid in main_meta_data.get("discoveredChildren", {}).items():
        if cname == "AImain":
            continue
        ccid_int = int(ccid)
        if ccid_int > 0:
            child_jobs[ccid_int] = (cname, pack_cache / f"child_{ccid_int}")

    if child_jobs:
        spec2_lines = []
        for ccid, (cname, c_cache) in sorted(child_jobs.items()):
            if c_cache.exists():
                shutil.rmtree(c_cache)
            spec2_lines.append(f"SPRITE:{ccid}:{c_cache}::1")
        spec2 = pack_cache / "spec_children.txt"
        spec2.write_text("\n".join(spec2_lines) + "\n", encoding="utf-8")
        subprocess.run(
            [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--extract-sprites", str(swf_path), str(spec2)],
            check=True,
        )
        for ccid, (cname, c_cache) in sorted(child_jobs.items()):
            out_child_dir = out_pack_dir / f"child_{ccid}"
            if out_child_dir.exists():
                shutil.rmtree(out_child_dir)
            out_child_dir.mkdir(parents=True, exist_ok=True)
            c_meta_path = c_cache / "metadata.json"
            c_res = pack_frames_directory(c_cache / "frames", c_meta_path, out_child_dir)
            for pg in c_res["pages"]:
                write_texture_meta(out_child_dir / pg["file"], f"BVN/Assists/{pack_id}/child_{ccid}/{pg['file']}")
            c_meta_data = json.loads(c_meta_path.read_text(encoding="utf-8"))
            if ccid in symbol_as:
                c_ast = as3_timeline.parse_sprite_timeline_scripts(symbol_as[ccid].read_text(encoding="utf-8", errors="ignore"))
                c_meta_data["scripts"] = _compact_timeline_ast(c_ast)
            else:
                c_meta_data["scripts"] = {}
            children_bundle[str(ccid)] = c_meta_data

    assist_bundle = {
        "pack": pack_id,
        "id": meta["variants"][0]["id"] if meta.get("variants") else pack_id,
        "actions": parsed_assist["actions"],
        "main": main_meta_data,
        "children": children_bundle,
        "soundCids": snd_cid_map,
        "soundSymbols": snd_sym_map,
    }
    data_path = out_pack_dir / "data.json"
    data_path.write_text(json.dumps(assist_bundle, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    write_text_asset_meta(data_path, f"BVN/Assists/{pack_id}/data.json")
    return {"pack": pack_id, "children": len(children_bundle), "sounds": len(snd_cid_map)}


def extract_map_pack(
    pack_id: str,
    pack_dir: Path,
    unity_res: Path,
    cp: str,
) -> dict[str, Any]:
    """Extract a map pack (layer PNGs + normalized floor/bounds JSON)."""
    meta = json.loads((pack_dir / "meta.json").read_text(encoding="utf-8"))
    swf_path = pack_dir / meta["file"]
    out_map_dir = unity_res / "Maps" / pack_id
    if out_map_dir.exists():
        shutil.rmtree(out_map_dir)
    out_map_dir.mkdir(parents=True, exist_ok=True)
    subprocess.run(
        [JAVA_BIN, JAVA_MEM_FLAG, "-cp", cp, "RenderSwfBatch", "--extract-map", str(swf_path), str(out_map_dir)],
        check=True,
    )
    map_data = json.loads((out_map_dir / "map.json").read_text(encoding="utf-8"))
    if not map_data.get("layers"):
        # Fallback for DoSWF-protected maps (e.g. mountain.swf) whose DefineSprite wrappers fail FFDec tag parsing.
        import sys
        tools_root = str(Path(__file__).resolve().parents[1])
        if tools_root not in sys.path:
            sys.path.insert(0, tools_root)
        import swf_decompiler
        from PIL import Image

        parsed_swf = swf_decompiler.parse_swf(swf_path)
        tmp_imgs = out_map_dir / "_raw_imgs"
        swf_decompiler.extract_images(parsed_swf, tmp_imgs)
        raw_pngs = sorted(tmp_imgs.glob("*.png"), key=lambda p: p.stat().st_size, reverse=True)
        sized: list[tuple[Path, int, int, bool]] = []
        for rp in raw_pngs:
            with Image.open(rp) as im:
                alpha_min = im.convert("RGBA").getchannel("A").getextrema()[0]
                sized.append((rp, im.width, im.height, alpha_min < 255))
        opaque_imgs = [x for x in sized if not x[3]] or sized
        alpha_imgs = [x for x in sized if x[3]]
        layers_out: dict[str, dict[str, int]] = {}
        bottom_y = int(round(float(map_data.get("bottom", 600))))
        if opaque_imgs:
            src_bg, bw, bh, _ = max(opaque_imgs, key=lambda x: x[1] * x[2])
            bg_dst = out_map_dir / "bg.png"
            if bw > 2000 or bh > 600:
                with Image.open(src_bg) as im:
                    scale = max(800.0 / bw, 600.0 / bh)
                    nw, nh = min(2000, max(800, int(round(bw * scale)))), min(800, max(600, int(round(bh * scale))))
                    im.resize((nw, nh), Image.Resampling.LANCZOS).save(bg_dst)
                    bw, bh = nw, nh
            else:
                shutil.copy2(src_bg, bg_dst)
            layers_out["bg"] = {"x": 0, "y": bottom_y - bh, "w": bw, "h": bh}
        if alpha_imgs:
            src_map, mw, mh, _ = max(alpha_imgs, key=lambda x: x[1] * x[2])
            map_dst = out_map_dir / "map.png"
            shutil.copy2(src_map, map_dst)
            layers_out["map"] = {"x": 0, "y": bottom_y - mh, "w": mw, "h": mh}
        if tmp_imgs.exists():
            shutil.rmtree(tmp_imgs)
        map_data["layers"] = layers_out

    map_data["id"] = meta.get("id", pack_id)
    map_data["bgm"] = meta.get("bgm", "")
    data_path = out_map_dir / "data.json"
    data_path.write_text(json.dumps(map_data, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    (out_map_dir / "map.json").unlink(missing_ok=True)
    write_text_asset_meta(data_path, f"BVN/Maps/{pack_id}/data.json")

    for layer_png in out_map_dir.glob("*.png"):
        write_texture_meta(layer_png, f"BVN/Maps/{pack_id}/{layer_png.name}")

    return {"pack": pack_id, "layers": list(map_data.get("layers", {}).keys()), "floors": len(map_data.get("floors", []))}
