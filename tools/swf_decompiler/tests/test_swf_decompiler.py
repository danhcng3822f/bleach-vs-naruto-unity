"""Tests for pure-Python custom SWF decompiler."""

from __future__ import annotations

import struct
import sys
import zlib
from pathlib import Path

import pytest
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
import swf_decompiler

ROOT = Path(__file__).resolve().parents[3]
WIN_UI = ROOT / "source/tag-assets/shared/lib/swf/win_ui.swf"
MOB_UI = ROOT / "source/tag-assets/shared/lib/swf/mob_ui.swf"
ICHIGO = ROOT / "source/tag-assets/shared/assets/assets/packs/fighters/ichigo/ichigo.swf"
SASUKE = ROOT / "source/tag-assets/shared/assets/assets/packs/fighters/sasuke/sasuke.swf"
EFFECT_SWF = Path("/home/danhluong/Workspace/BVSN-Coderetry/build/assets-unpacked/assets/effect.swf")


def test_parse_synthetic_fws_and_cws(tmp_path: Path):
    def make_tag(tag_id: int, payload: bytes) -> bytes:
        return struct.pack("<H", (tag_id << 6) | len(payload)) + payload

    sym_payload = struct.pack("<HH", 1, 0) + b"Main\x00"
    body = (
        b"\x00"
        + struct.pack("<HH", 30 << 8, 1)
        + make_tag(9, b"\x10\x20\x30")
        + make_tag(76, sym_payload)
        + make_tag(1, b"")
        + make_tag(0, b"")
    )
    total_len = 8 + len(body)
    fws_bytes = b"FWS\x0a" + struct.pack("<I", total_len) + body
    cws_bytes = b"CWS\x0a" + struct.pack("<I", total_len) + zlib.compress(body)

    fws_path = tmp_path / "syn_fws.swf"
    cws_path = tmp_path / "syn_cws.swf"
    fws_path.write_bytes(fws_bytes)
    cws_path.write_bytes(cws_bytes)

    for expected_sig, path in (("FWS", fws_path), ("CWS", cws_path)):
        swf = swf_decompiler.parse_swf(path)
        assert swf.signature == expected_sig
        assert swf.frame_rate == 30.0
        assert swf.symbols.get("Main") == 0
        assert [t.name for t in swf.tags] == ["SetBackgroundColor", "SymbolClass", "ShowFrame", "End"]


def test_parse_win_ui_nested_swf(tmp_path: Path):
    if not WIN_UI.exists():
        pytest.skip(f"Missing local SWF source fixture: {WIN_UI}")
    swf = swf_decompiler.parse_swf(WIN_UI)
    assert swf.signature == "CWS"
    assert swf.frame_rate == 30.0
    nested = swf_decompiler.extract_nested_swfs(swf, tmp_path / "nested")
    assert len(nested) >= 2
    content_entry = max(nested, key=lambda d: d["size"])
    inner_swf = swf_decompiler.parse_swf(content_entry["file"])
    assert "room_mc" in inner_swf.symbols
    assert len(inner_swf.images) > 10
    imgs = swf_decompiler.extract_images(inner_swf, tmp_path / "win_imgs")
    assert len(imgs) > 10


def test_parse_mob_ui_images_and_abc(tmp_path: Path):
    if not MOB_UI.exists():
        pytest.skip(f"Missing local SWF source fixture: {MOB_UI}")
    swf = swf_decompiler.parse_swf(MOB_UI)
    assert "screen_pad_set_ui_mc" in swf.symbols
    assert len(swf.abc_blocks) >= 1
    assert any("screen_pad_set_ui_mc" in c for a in swf.abc_blocks for c in a.classes)
    imgs = swf_decompiler.extract_images(swf, tmp_path / "mob_imgs")
    assert len(imgs) >= 10
    first_png = next((tmp_path / "mob_imgs").glob("*.png"))
    with Image.open(first_png) as im:
        assert im.mode == "RGBA"
        assert im.size[0] > 0 and im.size[1] > 0


def test_extract_fighter_sounds_and_sprites(tmp_path: Path):
    if not ICHIGO.exists():
        pytest.skip(f"Missing local SWF source fixture: {ICHIGO}")
    swf = swf_decompiler.parse_swf(ICHIGO)
    assert "main_mc" in swf.symbols
    main_sp = swf.sprites[swf.symbols["main_mc"]]
    assert main_sp.frame_count >= 4
    snds = swf_decompiler.extract_sounds(swf, tmp_path / "ichigo_snds")
    assert len(snds["byCid"]) >= 50
    assert "snd_die" in snds["bySymbol"]


def test_obfuscated_sasuke_doabc_and_symbols():
    if not SASUKE.exists():
        pytest.skip(f"Missing local SWF source fixture: {SASUKE}")
    swf = swf_decompiler.parse_swf(SASUKE)
    assert "main_mc" in swf.symbols
    assert all("{invalid_utf8=" not in sym for sym in swf.symbols)
    assert len(swf.sprites) >= 10
    assert len(swf.abc_blocks) >= 1


def test_effect_swf_sounds_and_bitmaps(tmp_path: Path):
    if not EFFECT_SWF.exists():
        pytest.skip(f"Missing local SWF source fixture: {EFFECT_SWF}")
    swf = swf_decompiler.parse_swf(EFFECT_SWF)
    assert "XG_kan2" in swf.symbols
    assert "snd_kan1" in swf.symbols
    snds = swf_decompiler.extract_sounds(swf, tmp_path / "fx_snds")
    assert len(snds["bySymbol"]) >= 25
    assert "snd_kan1" in snds["bySymbol"]
    assert (tmp_path / "fx_snds" / snds["bySymbol"]["snd_kan1"]).stat().st_size > 100
