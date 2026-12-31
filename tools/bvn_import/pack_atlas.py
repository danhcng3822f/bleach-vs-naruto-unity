"""Texture atlas packer for extracted BVN frame PNGs.

Packs loose ``frame_XXXX.png`` files into <= 2048x2048 RGBA PNG atlases with 1px
extrude/gutter padding, rewrites ``metadata.json`` sprite entries with UV boxes,
and deletes the intermediate loose PNGs to keep Unity Resources compact.
"""

from __future__ import annotations

import json
import os
from pathlib import Path
from typing import Any

from PIL import Image


def pack_frames_directory(
    frames_dir: Path,
    metadata_path: Path,
    out_dir: Path,
    atlas_prefix: str = "atlas",
    max_size: int = 2048,
    padding: int = 1,
) -> dict[str, Any]:
    """Pack ``frames_dir/frame_*.png`` into atlases in ``out_dir`` and update metadata."""
    meta = json.loads(metadata_path.read_text(encoding="utf-8"))
    frames = meta.get("frames", [])

    # Gather unique sprite indices referenced in frames
    unique_map: dict[int, tuple[int, int, int, int]] = {}
    for fr in frames:
        si = int(fr.get("s", -1))
        if si >= 0 and si not in unique_map:
            unique_map[si] = (int(fr["w"]), int(fr["h"]), int(fr["ox"]), int(fr["oy"]))

    cap = max_size - 2 * padding
    items: list[tuple[int, Path, int, int, int, int, tuple[int, int, int, int] | None]] = []
    for si in sorted(unique_map.keys()):
        p = frames_dir / f"frame_{si:04d}.png"
        if not p.exists():
            raise FileNotFoundError(f"Missing extracted frame PNG: {p}")
        w, h, ox, oy = unique_map[si]
        crop_box: tuple[int, int, int, int] | None = None
        if w > cap or h > cap:
            # Crop extreme offscreen tails (e.g. Aizen sbs pillar 166x4385) centered on Flash origin (0, 0).
            cw = min(w, cap)
            ch = min(h, cap)
            cx0 = max(0, min(w - cw, -ox - cw // 2))
            cy0 = max(0, min(h - ch, -oy - ch // 2))
            crop_box = (cx0, cy0, cx0 + cw, cy0 + ch)
            ox += cx0
            oy += cy0
            w, h = cw, ch
        items.append((si, p, w, h, ox, oy, crop_box))

    # Sort tallest-first for tight shelf packing
    items.sort(key=lambda t: (-t[3], -t[2], t[0]))

    pages: list[dict[str, Any]] = []
    placements: dict[int, dict[str, int]] = {}

    cur_placements: list[tuple[int, Path, int, int, int, int, int, int, tuple[int, int, int, int] | None]] = []
    cur_x = padding
    cur_y = padding
    row_h = 0
    page_max_w = 0
    page_max_h = 0

    def _flush_page() -> None:
        nonlocal cur_placements, cur_x, cur_y, row_h, page_max_w, page_max_h
        if not cur_placements:
            return
        pw = _next_pow2_or_tight(page_max_w + padding, max_size)
        ph = _next_pow2_or_tight(page_max_h + padding, max_size)
        atlas_img = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
        page_idx = len(pages)
        page_name = f"{atlas_prefix}_{page_idx}.png"
        for si, img_path, x, y, w, h, ox, oy, crop_box in cur_placements:
            with Image.open(img_path) as sp_img:
                rgba = sp_img.convert("RGBA")
                if crop_box is not None:
                    rgba = rgba.crop(crop_box)
                atlas_img.paste(rgba, (x, y))
            placements[si] = {
                "p": page_idx,
                "x": x,
                "y": y,
                "w": w,
                "h": h,
                "ox": ox,
                "oy": oy,
            }
        out_dir.mkdir(parents=True, exist_ok=True)
        atlas_img.save(out_dir / page_name, "PNG", optimize=True)
        pages.append({"file": page_name, "w": pw, "h": ph})
        cur_placements = []
        cur_x = padding
        cur_y = padding
        row_h = 0
        page_max_w = 0
        page_max_h = 0

    for si, img_path, w, h, ox, oy, crop_box in items:
        if w + 2 * padding > max_size or h + 2 * padding > max_size:
            raise ValueError(f"Frame {img_path} ({w}x{h}) exceeds max atlas size {max_size}")
        if cur_x + w + padding > max_size:
            cur_x = padding
            cur_y += row_h + padding
            row_h = 0
        if cur_y + h + padding > max_size:
            _flush_page()
        cur_placements.append((si, img_path, cur_x, cur_y, w, h, ox, oy, crop_box))
        row_h = max(row_h, h)
        page_max_w = max(page_max_w, cur_x + w)
        page_max_h = max(page_max_h, cur_y + h)
        cur_x += w + padding

    _flush_page()

    sprites: list[dict[str, int]] = []
    for si in range(len(unique_map)):
        if si not in placements:
            raise KeyError(f"Sprite index {si} missing placement")
        sprites.append(placements[si])

    meta["atlases"] = pages
    meta["sprites"] = sprites
    metadata_path.write_text(json.dumps(meta, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")

    # Delete loose PNGs so intermediate frame directories stay clean
    for p in frames_dir.glob("frame_*.png"):
        p.unlink()
    try:
        frames_dir.rmdir()
    except OSError:
        pass

    return {"pages": pages, "spriteCount": len(sprites)}


def _next_pow2_or_tight(val: int, cap: int) -> int:
    """Round up to multiple of 4 pixels (clean alignment without wasting NPOT slack)."""
    aligned = ((max(4, val) + 3) // 4) * 4
    return min(cap, aligned)
