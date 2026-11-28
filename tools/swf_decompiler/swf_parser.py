"""Pure-Python SWF binary parser supporting FWS/CWS/ZWS, images, sounds, sprites, nested SWFs, and DoABC."""

from __future__ import annotations

import lzma
import struct
import zlib
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

from .bitstream import BitReader, SwfMatrix, SwfRect

TAG_NAMES = {
    0: "End",
    1: "ShowFrame",
    2: "DefineShape",
    4: "PlaceObject",
    5: "RemoveObject",
    6: "DefineBits",
    8: "JPEGTables",
    9: "SetBackgroundColor",
    12: "DoAction",
    14: "DefineSound",
    15: "StartSound",
    20: "DefineBitsLossless",
    21: "DefineBitsJPEG2",
    22: "DefineShape2",
    26: "PlaceObject2",
    28: "RemoveObject2",
    32: "DefineShape3",
    34: "DefineButton2",
    35: "DefineBitsJPEG3",
    36: "DefineBitsLossless2",
    39: "DefineSprite",
    43: "FrameLabel",
    45: "SoundStreamHead2",
    46: "DefineMorphShape",
    56: "ExportAssets",
    60: "DefineVideoStream",
    69: "FileAttributes",
    70: "PlaceObject3",
    72: "DoABCDefine",
    75: "DefineFont3",
    76: "SymbolClass",
    77: "Metadata",
    82: "DoABC",
    83: "DefineShape4",
    86: "DefineSceneAndFrameLabelData",
    87: "DefineBinaryData",
    88: "DefineFontName",
}

SOUND_RATES = {0: 5512, 1: 11025, 2: 22050, 3: 44100}
SOUND_FORMATS = {0: "raw_be", 1: "adpcm", 2: "mp3", 3: "raw_le", 4: "nelly16", 5: "nelly8", 6: "nelly", 11: "speex"}


@dataclass
class SwfTag:
    tag_id: int
    name: str
    data: bytes


@dataclass
class ImageAsset:
    cid: int
    tag_id: int
    kind: str  # "jpeg", "lossless", "lossless2"
    raw_data: bytes
    alpha_data: bytes = b""
    bitmap_format: int = 0
    width: int = 0
    height: int = 0
    color_table_size: int = 0
    jpeg_tables: bytes = b""


@dataclass
class SoundAsset:
    cid: int
    fmt: str
    sample_rate: int
    is_16bit: bool
    is_stereo: bool
    sample_count: int
    raw_data: bytes


@dataclass
class BinaryDataAsset:
    cid: int
    payload: bytes
    nested_magic: str = ""


@dataclass
class SpriteFrameInfo:
    frame: int  # 1-based
    labels: list[str] = field(default_factory=list)
    placements: list[dict[str, Any]] = field(default_factory=list)
    removed_depths: list[int] = field(default_factory=list)
    sounds: list[int] = field(default_factory=list)


@dataclass
class SpriteInfo:
    cid: int
    frame_count: int
    frames: list[SpriteFrameInfo] = field(default_factory=list)
    label_to_frame: dict[str, int] = field(default_factory=dict)


@dataclass
class AbcScriptInfo:
    name: str
    flags: int
    strings: list[str]
    classes: list[str]
    method_count: int
    disassembly_preview: list[str] = field(default_factory=list)


@dataclass
class SwfFile:
    signature: str
    version: int
    file_length: int
    frame_rect: SwfRect
    frame_rate: float
    frame_count: int
    tags: list[SwfTag] = field(default_factory=list)
    tag_counts: dict[str, int] = field(default_factory=dict)
    symbols: dict[str, int] = field(default_factory=dict)
    cid_to_symbols: dict[int, list[str]] = field(default_factory=dict)
    images: dict[int, ImageAsset] = field(default_factory=dict)
    sounds: dict[int, SoundAsset] = field(default_factory=dict)
    sprites: dict[int, SpriteInfo] = field(default_factory=dict)
    binary_data: dict[int, BinaryDataAsset] = field(default_factory=dict)
    abc_blocks: list[AbcScriptInfo] = field(default_factory=list)
    jpeg_tables: bytes = b""


def decompress_swf_body(raw: bytes) -> tuple[str, int, int, bytes]:
    """Return ``(signature, version, declared_length, uncompressed_body)``."""
    if len(raw) < 8:
        raise ValueError("Data too short for SWF header")
    sig = raw[:3].decode("ascii", errors="replace")
    version = raw[3]
    file_len = struct.unpack_from("<I", raw, 4)[0]
    if sig == "FWS":
        return sig, version, file_len, raw[8:]
    if sig == "CWS":
        decomp = zlib.decompressobj()
        body = decomp.decompress(raw[8:])
        try:
            body += decomp.flush()
        except zlib.error:
            pass
        return sig, version, file_len, body
    if sig == "ZWS":
        # SWF13+ ZWS: bytes 8..12 compressed len LE, bytes 12..17 LZMA props, bytes 17.. payload
        if len(raw) < 17:
            raise ValueError("Truncated ZWS SWF")
        props = raw[12:17]
        uncomp_size = struct.pack("<Q", max(0, file_len - 8))
        alone_stream = props + uncomp_size + raw[17:]
        body = lzma.decompress(alone_stream, format=lzma.FORMAT_ALONE)
        return sig, version, file_len, body
    raise ValueError(f"Unsupported SWF signature: {sig!r}")


def _read_tag_stream(data: bytes, offset: int = 0) -> list[SwfTag]:
    tags: list[SwfTag] = []
    pos = offset
    n = len(data)
    while pos + 2 <= n:
        hdr = struct.unpack_from("<H", data, pos)[0]
        pos += 2
        tid = hdr >> 6
        tlen = hdr & 0x3F
        if tlen == 0x3F:
            if pos + 4 > n:
                break
            tlen = struct.unpack_from("<I", data, pos)[0]
            pos += 4
        tdata = data[pos:pos + tlen]
        pos += tlen
        name = TAG_NAMES.get(tid, f"Tag_{tid}")
        tags.append(SwfTag(tag_id=tid, name=name, data=tdata))
        if tid == 0:
            break
    return tags


def _parse_place_object(tid: int, data: bytes) -> dict[str, Any]:
    r = BitReader(data)
    flags = r.read_u8()
    flags2 = r.read_u8() if tid == 70 else 0
    depth = r.read_u16()
    info: dict[str, Any] = {"depth": depth, "flags": flags}
    if tid == 70 and (flags2 & 0x08):
        info["className"] = r.read_cstr()
    if flags & 0x02:
        info["cid"] = r.read_u16()
    if flags & 0x04:
        m: SwfMatrix = r.read_matrix()
        info["matrix"] = [m.scale_x, m.scale_y, m.rotate_skew0, m.rotate_skew1, m.translate_x, m.translate_y]
    if flags & 0x08:
        info["cxform"] = r.read_cxform_with_alpha()
    if flags & 0x10:
        info["ratio"] = r.read_u16()
    if flags & 0x20:
        info["name"] = r.read_cstr()
    if flags & 0x40:
        info["clipDepth"] = r.read_u16()
    return info


def _parse_sprite(data: bytes) -> SpriteInfo:
    r = BitReader(data)
    cid = r.read_u16()
    frame_count = r.read_u16()
    inner_tags = _read_tag_stream(data, 4)
    sprite = SpriteInfo(cid=cid, frame_count=frame_count)
    cur = SpriteFrameInfo(frame=1)
    for t in inner_tags:
        if t.tag_id == 43:  # FrameLabel
            lbl = t.data.split(b"\x00", 1)[0].decode("utf-8", errors="replace")
            if lbl:
                cur.labels.append(lbl)
                sprite.label_to_frame.setdefault(lbl, cur.frame)
        elif t.tag_id in (26, 70):  # PlaceObject2/3
            try:
                cur.placements.append(_parse_place_object(t.tag_id, t.data))
            except Exception:
                pass
        elif t.tag_id == 28 and len(t.data) >= 2:  # RemoveObject2
            cur.removed_depths.append(struct.unpack_from("<H", t.data, 0)[0])
        elif t.tag_id == 5 and len(t.data) >= 4:  # RemoveObject
            cur.removed_depths.append(struct.unpack_from("<H", t.data, 2)[0])
        elif t.tag_id == 15 and len(t.data) >= 2:  # StartSound
            cur.sounds.append(struct.unpack_from("<H", t.data, 0)[0])
        elif t.tag_id == 1:  # ShowFrame
            sprite.frames.append(cur)
            cur = SpriteFrameInfo(frame=len(sprite.frames) + 1)
        elif t.tag_id == 0:
            break
    return sprite


def _disassemble_avm2_preview(code: bytes, strings: list[str], multinames: list[str], limit: int = 24) -> list[str]:
    """Minimal safe AVM2 bytecode disassembler for key stack/call/string instructions."""
    out: list[str] = []
    r = BitReader(code)
    try:
        while r.remaining > 0 and len(out) < limit:
            op = r.read_u8()
            if op == 0x02:
                out.append("nop")
            elif op == 0x20:
                out.append("pushnull")
            elif op == 0x24:
                out.append(f"pushbyte {r.read_s8()}")
            elif op == 0x25:
                out.append(f"pushshort {r.read_u30()}")
            elif op == 0x26:
                out.append("pushtrue")
            elif op == 0x27:
                out.append("pushfalse")
            elif op == 0x2C:
                idx = r.read_u30()
                s = strings[idx] if idx < len(strings) else f"#{idx}"
                out.append(f"pushstring {s!r}")
            elif op in (0x2D, 0x2E, 0x2F):
                r.read_u30()
            elif op in (0xD0, 0xD1, 0xD2, 0xD3):
                out.append(f"getlocal_{op - 0xD0}")
            elif op == 0x30:
                out.append("pushscope")
            elif op == 0x47:
                out.append("returnvoid")
            elif op == 0x48:
                out.append("returnvalue")
            elif op == 0x5D:
                idx = r.read_u30()
                mn = multinames[idx] if idx < len(multinames) else f"mn#{idx}"
                out.append(f"findpropstrict {mn}")
            elif op == 0x60:
                idx = r.read_u30()
                mn = multinames[idx] if idx < len(multinames) else f"mn#{idx}"
                out.append(f"getlex {mn}")
            elif op in (0x46, 0x4F):
                idx = r.read_u30()
                argc = r.read_u30()
                mn = multinames[idx] if idx < len(multinames) else f"mn#{idx}"
                op_name = "callproperty" if op == 0x46 else "callpropvoid"
                out.append(f"{op_name} {mn}({argc})")
            else:
                break
    except Exception:
        pass
    return out


def _parse_abc(tid: int, data: bytes) -> AbcScriptInfo:
    r = BitReader(data)
    name = ""
    flags = 0
    if tid == 82 and len(data) > 4:  # DoABC2 / DoABC
        flags = r.read_u32()
        name = r.read_cstr()
    minor = r.read_u16()
    major = r.read_u16()
    _ = (minor, major)

    # Constant pool: ints
    int_cnt = r.read_u30()
    for _ in range(max(0, int_cnt - 1)):
        r.read_s32_var()
    uint_cnt = r.read_u30()
    for _ in range(max(0, uint_cnt - 1)):
        r.read_u32_var()
    dbl_cnt = r.read_u30()
    for _ in range(max(0, dbl_cnt - 1)):
        r.read_f64()

    # Strings (index 0 = "*")
    str_cnt = r.read_u30()
    strings: list[str] = [""]
    for _ in range(max(0, str_cnt - 1)):
        slen = r.read_u30()
        s = r.read_bytes(slen).decode("utf-8", errors="replace")
        strings.append(s)

    # Namespaces
    ns_cnt = r.read_u30()
    namespaces: list[str] = [""]
    for _ in range(max(0, ns_cnt - 1)):
        r.read_u8()  # kind
        ni = r.read_u30()
        namespaces.append(strings[ni] if ni < len(strings) else "")

    # Namespace sets
    nss_cnt = r.read_u30()
    for _ in range(max(0, nss_cnt - 1)):
        c = r.read_u30()
        for _ in range(c):
            r.read_u30()

    # Multinames
    mn_cnt = r.read_u30()
    multinames: list[str] = ["*"]
    for _ in range(max(0, mn_cnt - 1)):
        kind = r.read_u8()
        if kind in (0x07, 0x0D):  # QName, QNameA
            ns_i = r.read_u30()
            nm_i = r.read_u30()
            ns = namespaces[ns_i] if ns_i < len(namespaces) else ""
            nm = strings[nm_i] if nm_i < len(strings) else ""
            multinames.append(f"{ns}.{nm}" if ns else nm)
        elif kind in (0x0F, 0x10):  # RTQName
            nm_i = r.read_u30()
            multinames.append(strings[nm_i] if nm_i < len(strings) else "")
        elif kind in (0x11, 0x12):  # RTQNameL
            multinames.append("[]")
        elif kind in (0x09, 0x0E):  # Multiname
            nm_i = r.read_u30()
            r.read_u30()
            multinames.append(strings[nm_i] if nm_i < len(strings) else "")
        elif kind in (0x1B, 0x1C):  # MultinameL
            r.read_u30()
            multinames.append("[]")
        elif kind == 0x1D:  # TypeName
            r.read_u30()
            pc = r.read_u30()
            for _ in range(pc):
                r.read_u30()
            multinames.append("Type<>")
        else:
            multinames.append(f"mn_kind_{kind}")

    # Methods
    method_cnt = r.read_u30()
    for _ in range(method_cnt):
        param_cnt = r.read_u30()
        r.read_u30()  # return_type
        for _ in range(param_cnt):
            r.read_u30()
        r.read_u30()  # name
        mflags = r.read_u8()
        if mflags & 0x08:  # HAS_OPTIONAL
            oc = r.read_u30()
            for _ in range(oc):
                r.read_u30()
                r.read_u8()
        if mflags & 0x80:  # HAS_PARAM_NAMES
            for _ in range(param_cnt):
                r.read_u30()

    # Metadata
    meta_cnt = r.read_u30()
    for _ in range(meta_cnt):
        r.read_u30()
        ic = r.read_u30()
        for _ in range(ic * 2):
            r.read_u30()

    # Instances & Classes
    cls_cnt = r.read_u30()
    classes: list[str] = []
    for _ in range(cls_cnt):
        nm_i = r.read_u30()
        if nm_i < len(multinames) and multinames[nm_i]:
            classes.append(multinames[nm_i])
        r.read_u30()  # super_name
        cflags = r.read_u8()
        if cflags & 0x08:
            r.read_u30()
        iface_cnt = r.read_u30()
        for _ in range(iface_cnt):
            r.read_u30()
        r.read_u30()  # iinit
        _skip_traits(r)

    for _ in range(cls_cnt):
        r.read_u30()  # cinit
        _skip_traits(r)

    # Scripts
    scr_cnt = r.read_u30()
    for _ in range(scr_cnt):
        r.read_u30()
        _skip_traits(r)

    # Method bodies (peek first non-empty body disassembly)
    disasm: list[str] = []
    if r.remaining > 0:
        body_cnt = r.read_u30()
        for _ in range(min(3, body_cnt)):
            r.read_u30()  # method
            r.read_u30()  # max_stack
            r.read_u30()  # local_count
            r.read_u30()  # init_scope_depth
            r.read_u30()  # max_scope_depth
            clen = r.read_u30()
            cbytes = r.read_bytes(clen)
            if not disasm and cbytes:
                disasm = _disassemble_avm2_preview(cbytes, strings, multinames)
            exc_cnt = r.read_u30()
            for _ in range(exc_cnt):
                for _ in range(5):
                    r.read_u30()
            _skip_traits(r)

    return AbcScriptInfo(
        name=name,
        flags=flags,
        strings=[s for s in strings if s],
        classes=classes,
        method_count=method_cnt,
        disassembly_preview=disasm,
    )


def _skip_traits(r: BitReader) -> None:
    cnt = r.read_u30()
    for _ in range(cnt):
        r.read_u30()  # name
        kind_byte = r.read_u8()
        kind = kind_byte & 0x0F
        if kind in (0, 6):  # Slot, Const
            r.read_u30()
            r.read_u30()
            vi = r.read_u30()
            if vi != 0:
                r.read_u8()
        elif kind in (1, 2, 3):  # Method, Getter, Setter
            r.read_u30()
            r.read_u30()
        elif kind == 4:  # Class
            r.read_u30()
            r.read_u30()
        elif kind == 5:  # Function
            r.read_u30()
            r.read_u30()
        if kind_byte & 0x40:  # ATTR_Metadata
            mc = r.read_u30()
            for _ in range(mc):
                r.read_u30()


def parse_swf_bytes(raw: bytes) -> SwfFile:
    """Parse an entire SWF byte buffer into structured tags, images, sounds, sprites, and DoABC."""
    sig, ver, file_len, body = decompress_swf_body(raw)
    hdr_reader = BitReader(body)
    rect = hdr_reader.read_rect()
    fps_raw = hdr_reader.read_u16()
    fps = fps_raw / 256.0
    frame_count = hdr_reader.read_u16()
    tags = _read_tag_stream(body, hdr_reader.pos)

    swf = SwfFile(
        signature=sig,
        version=ver,
        file_length=file_len,
        frame_rect=rect,
        frame_rate=fps,
        frame_count=frame_count,
        tags=tags,
    )

    for t in tags:
        swf.tag_counts[t.name] = swf.tag_counts.get(t.name, 0) + 1
        tid = t.tag_id
        d = t.data

        if tid == 8:  # JPEGTables
            swf.jpeg_tables = d
        elif tid == 6 and len(d) >= 2:  # DefineBits
            cid = struct.unpack_from("<H", d, 0)[0]
            swf.images[cid] = ImageAsset(cid=cid, tag_id=tid, kind="jpeg", raw_data=d[2:], jpeg_tables=swf.jpeg_tables)
        elif tid == 21 and len(d) >= 2:  # DefineBitsJPEG2
            cid = struct.unpack_from("<H", d, 0)[0]
            swf.images[cid] = ImageAsset(cid=cid, tag_id=tid, kind="jpeg", raw_data=d[2:])
        elif tid in (35, 90) and len(d) >= 6:  # DefineBitsJPEG3 / 4
            cid = struct.unpack_from("<H", d, 0)[0]
            alpha_off = struct.unpack_from("<I", d, 2)[0]
            base = 8 if tid == 90 else 6
            img_bytes = d[base:base + alpha_off]
            alpha_bytes = d[base + alpha_off:]
            swf.images[cid] = ImageAsset(cid=cid, tag_id=tid, kind="jpeg", raw_data=img_bytes, alpha_data=alpha_bytes)
        elif tid in (20, 36) and len(d) >= 7:  # DefineBitsLossless / 2
            cid, fmt, w, h = struct.unpack_from("<HBHH", d, 0)
            pos = 7
            cts = 0
            if fmt == 3 and pos < len(d):
                cts = d[pos] + 1
                pos += 1
            swf.images[cid] = ImageAsset(
                cid=cid,
                tag_id=tid,
                kind="lossless2" if tid == 36 else "lossless",
                raw_data=d[pos:],
                bitmap_format=fmt,
                width=w,
                height=h,
                color_table_size=cts,
            )
        elif tid == 14 and len(d) >= 7:  # DefineSound
            cid = struct.unpack_from("<H", d, 0)[0]
            flags = d[2]
            fmt_id = (flags >> 4) & 0x0F
            rate = SOUND_RATES.get((flags >> 2) & 0x03, 44100)
            is_16 = bool((flags >> 1) & 0x01)
            is_stereo = bool(flags & 0x01)
            sample_count = struct.unpack_from("<I", d, 3)[0]
            swf.sounds[cid] = SoundAsset(
                cid=cid,
                fmt=SOUND_FORMATS.get(fmt_id, f"fmt_{fmt_id}"),
                sample_rate=rate,
                is_16bit=is_16,
                is_stereo=is_stereo,
                sample_count=sample_count,
                raw_data=d[7:],
            )
        elif tid == 39 and len(d) >= 4:  # DefineSprite
            try:
                sp = _parse_sprite(d)
                swf.sprites[sp.cid] = sp
            except Exception:
                pass
        elif tid in (56, 76) and len(d) >= 2:  # ExportAssets / SymbolClass
            cnt = struct.unpack_from("<H", d, 0)[0]
            q = 2
            for _ in range(cnt):
                if q + 2 > len(d):
                    break
                scid = struct.unpack_from("<H", d, q)[0]
                q += 2
                nul = d.find(b"\x00", q)
                if nul == -1:
                    break
                sym = d[q:nul].decode("utf-8", errors="replace")
                q = nul + 1
                if sym and "{invalid_utf8=" not in sym:
                    swf.symbols[sym] = scid
                    swf.cid_to_symbols.setdefault(scid, []).append(sym)
        elif tid == 87 and len(d) >= 6:  # DefineBinaryData
            cid = struct.unpack_from("<H", d, 0)[0]
            payload = d[6:]
            magic = payload[:3].decode("ascii", errors="replace") if payload[:3] in (b"CWS", b"FWS", b"ZWS") else ""
            swf.binary_data[cid] = BinaryDataAsset(cid=cid, payload=payload, nested_magic=magic)
        elif tid in (72, 82):  # DoABC
            try:
                swf.abc_blocks.append(_parse_abc(tid, d))
            except Exception:
                pass

    return swf


def parse_swf(path: str | Path) -> SwfFile:
    """Load and parse an SWF file from disk."""
    return parse_swf_bytes(Path(path).read_bytes())
