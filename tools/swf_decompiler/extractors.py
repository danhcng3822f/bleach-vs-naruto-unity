"""Image, Sound, Nested-SWF, and JSON report extractors built on swf_parser."""

from __future__ import annotations

import io
import re
import struct
import wave
import zlib
from pathlib import Path
from typing import Any

from PIL import Image

from .swf_parser import ImageAsset, SoundAsset, SwfFile


def _sanitize_name(name: str) -> str:
    return re.sub(r"[^A-Za-z0-9_.-]+", "_", name).strip("_") or "asset"


def _unpremultiply_rgba(r: int, g: int, b: int, a: int) -> tuple[int, int, int, int]:
    if a <= 0:
        return (0, 0, 0, 0)
    if a >= 255:
        return (r, g, b, 255)
    return (
        min(255, (r * 255 + (a >> 1)) // a),
        min(255, (g * 255 + (a >> 1)) // a),
        min(255, (b * 255 + (a >> 1)) // a),
        a,
    )


def _decode_image_asset(asset: ImageAsset) -> Image.Image | None:
    if asset.kind == "jpeg":
        raw = asset.raw_data
        # Strip legacy Flash JPEG erroneous EOI+SOI header marker (FF D9 FF D8)
        if raw.startswith(b"\xff\xd9\xff\xd8"):
            raw = raw[2:]
        if asset.jpeg_tables and raw.startswith(b"\xff\xd8") and len(asset.jpeg_tables) > 4:
            # Merge JPEGTables if DefineBits omitted Huffman/Quant tables
            tbl = asset.jpeg_tables
            if tbl.startswith(b"\xff\xd8"):
                tbl = tbl[2:]
            if tbl.endswith(b"\xff\xd9"):
                tbl = tbl[:-2]
            raw = b"\xff\xd8" + tbl + raw[2:]
        try:
            im = Image.open(io.BytesIO(raw))
            im.load()
        except Exception:
            return None
        if asset.alpha_data:
            try:
                alpha_bytes = zlib.decompress(asset.alpha_data)
                im_rgba = im.convert("RGBA")
                w, h = im_rgba.size
                if len(alpha_bytes) >= w * h:
                    a_img = Image.frombytes("L", (w, h), alpha_bytes[: w * h])
                    im_rgba.putalpha(a_img)
                return im_rgba
            except Exception:
                return im.convert("RGBA")
        return im.convert("RGBA")

    # DefineBitsLossless / DefineBitsLossless2
    w, h = asset.width, asset.height
    if w <= 0 or h <= 0:
        return None
    try:
        uncomp = zlib.decompress(asset.raw_data)
    except Exception:
        return None

    has_alpha = asset.kind == "lossless2"
    buf = bytearray(w * h * 4)

    if asset.bitmap_format == 3:  # Colormapped
        entry_sz = 4 if has_alpha else 3
        cts = asset.color_table_size
        palette: list[tuple[int, int, int, int]] = []
        for i in range(cts):
            off = i * entry_sz
            if off + entry_sz > len(uncomp):
                break
            r, g, b = uncomp[off], uncomp[off + 1], uncomp[off + 2]
            if has_alpha:
                palette.append(_unpremultiply_rgba(r, g, b, uncomp[off + 3]))
            else:
                palette.append((r, g, b, 255))
        pix_off = cts * entry_sz
        stride = (w + 3) & ~3
        for y in range(h):
            row_start = pix_off + y * stride
            dst_row = y * w * 4
            for x in range(w):
                idx = uncomp[row_start + x] if row_start + x < len(uncomp) else 0
                c = palette[idx] if idx < len(palette) else (0, 0, 0, 0)
                buf[dst_row + x * 4 : dst_row + x * 4 + 4] = bytes(c)
        return Image.frombytes("RGBA", (w, h), bytes(buf))

    if asset.bitmap_format == 4:  # 15-bit RGB (tag 20)
        stride = ((w * 2) + 3) & ~3
        for y in range(h):
            row_start = y * stride
            dst_row = y * w * 4
            for x in range(w):
                p = struct.unpack_from(">H", uncomp, row_start + x * 2)[0]
                r = ((p >> 10) & 0x1F) << 3
                g = ((p >> 5) & 0x1F) << 3
                b = (p & 0x1F) << 3
                buf[dst_row + x * 4 : dst_row + x * 4 + 4] = bytes((r, g, b, 255))
        return Image.frombytes("RGBA", (w, h), bytes(buf))

    if asset.bitmap_format == 5:  # 32-bit ARGB / XRGB
        needed = w * h * 4
        if len(uncomp) < needed:
            return None
        if not has_alpha:
            for i in range(0, needed, 4):
                buf[i] = uncomp[i + 1]
                buf[i + 1] = uncomp[i + 2]
                buf[i + 2] = uncomp[i + 3]
                buf[i + 3] = 255
        else:
            for i in range(0, needed, 4):
                a = uncomp[i]
                if a == 0:
                    continue
                if a == 255:
                    buf[i] = uncomp[i + 1]
                    buf[i + 1] = uncomp[i + 2]
                    buf[i + 2] = uncomp[i + 3]
                    buf[i + 3] = 255
                else:
                    r, g, b, _ = _unpremultiply_rgba(uncomp[i + 1], uncomp[i + 2], uncomp[i + 3], a)
                    buf[i] = r
                    buf[i + 1] = g
                    buf[i + 2] = b
                    buf[i + 3] = a
        return Image.frombytes("RGBA", (w, h), bytes(buf))

    return None


def extract_images(swf: SwfFile, out_dir: str | Path) -> dict[str, str]:
    """Decode and save all bitmap characters in ``swf`` to PNG files under ``out_dir``."""
    out = Path(out_dir)
    out.mkdir(parents=True, exist_ok=True)
    exported: dict[str, str] = {}
    for cid, asset in sorted(swf.images.items()):
        im = _decode_image_asset(asset)
        if im is None:
            continue
        syms = swf.cid_to_symbols.get(cid, [])
        stem = _sanitize_name(syms[0]) if syms else f"img_{cid}"
        fname = f"{stem}.png"
        im.save(out / fname, "PNG")
        exported[str(cid)] = fname
        for sym in syms:
            exported[sym] = fname
    return exported


def _write_sound_asset(asset: SoundAsset, dst_stem: Path) -> Path | None:
    if asset.fmt == "mp3":
        if len(asset.raw_data) <= 2:
            return None
        # First 2 bytes are signed 16-bit SeekSamples encoder delay
        mp3_bytes = asset.raw_data[2:]
        if len(mp3_bytes) < 64:
            return None
        out_path = Path(str(dst_stem) + ".mp3")
        out_path.write_bytes(mp3_bytes)
        return out_path
    if asset.fmt in ("raw_be", "raw_le"):
        if len(asset.raw_data) < 32:
            return None
        pcm = bytearray(asset.raw_data)
        if asset.fmt == "raw_be" and asset.is_16bit:
            for i in range(0, len(pcm) - 1, 2):
                pcm[i], pcm[i + 1] = pcm[i + 1], pcm[i]
        out_path = Path(str(dst_stem) + ".wav")
        with wave.open(str(out_path), "wb") as wf:
            wf.setnchannels(2 if asset.is_stereo else 1)
            wf.setsampwidth(2 if asset.is_16bit else 1)
            wf.setframerate(asset.sample_rate)
            wf.writeframes(bytes(pcm))
        return out_path
    return None


def extract_sounds(swf: SwfFile, out_dir: str | Path) -> dict[str, Any]:
    """Extract all DefineSound tags in ``swf`` to MP3/WAV files under ``out_dir``."""
    out = Path(out_dir)
    out.mkdir(parents=True, exist_ok=True)
    by_cid: dict[str, str] = {}
    by_symbol: dict[str, str] = {}
    for cid, asset in sorted(swf.sounds.items()):
        syms = swf.cid_to_symbols.get(cid, [])
        stem = _sanitize_name(syms[0]) if syms else f"snd_{cid}"
        saved = _write_sound_asset(asset, out / stem)
        if saved is None:
            continue
        by_cid[str(cid)] = saved.name
        for sym in syms:
            by_symbol[sym] = saved.name
    return {"byCid": by_cid, "bySymbol": by_symbol}


def extract_nested_swfs(swf: SwfFile, out_dir: str | Path) -> list[dict[str, Any]]:
    """Extract any embedded SWF streams inside DefineBinaryData tags."""
    out = Path(out_dir)
    out.mkdir(parents=True, exist_ok=True)
    items: list[dict[str, Any]] = []
    for cid, bd in sorted(swf.binary_data.items()):
        if not bd.nested_magic:
            continue
        syms = swf.cid_to_symbols.get(cid, [])
        stem = _sanitize_name(syms[0]) if syms else f"bin_{cid}"
        out_path = out / f"{stem}.swf"
        out_path.write_bytes(bd.payload)
        items.append({"cid": cid, "magic": bd.nested_magic, "size": len(bd.payload), "file": str(out_path)})
    return items


def dump_report(swf: SwfFile) -> dict[str, Any]:
    """Return structured JSON-serializable inspection summary of ``swf``."""
    return {
        "signature": swf.signature,
        "version": swf.version,
        "fileLength": swf.file_length,
        "rect": {
            "xmin": swf.frame_rect.xmin,
            "ymin": swf.frame_rect.ymin,
            "w": swf.frame_rect.width,
            "h": swf.frame_rect.height,
        },
        "frameRate": swf.frame_rate,
        "frameCount": swf.frame_count,
        "tagCounts": swf.tag_counts,
        "symbolCount": len(swf.symbols),
        "symbols": swf.symbols,
        "imageCount": len(swf.images),
        "soundCount": len(swf.sounds),
        "spriteCount": len(swf.sprites),
        "nestedSwfCount": sum(1 for bd in swf.binary_data.values() if bd.nested_magic),
        "abc": [
            {
                "name": a.name,
                "classCount": len(a.classes),
                "classes": a.classes[:20],
                "methodCount": a.method_count,
                "stringCount": len(a.strings),
                "disassemblyPreview": a.disassembly_preview,
            }
            for a in swf.abc_blocks
        ],
    }
