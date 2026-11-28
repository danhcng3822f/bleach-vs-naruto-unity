"""Integration tests verifying imported BVN 3.7 Unity Resources output."""

from __future__ import annotations

import json
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
BVN_RES = ROOT / "unity/Assets/Resources/BVN"


def test_full_catalog_counts_and_starter_extracted():
    cat_path = BVN_RES / "Data/catalog.json"
    assert cat_path.exists(), f"Missing {cat_path}"
    cat = json.loads(cat_path.read_text(encoding="utf-8"))

    assert len(cat["fighters"]) >= 65
    assert len(cat["assists"]) >= 40
    assert len(cat["maps"]) >= 18

    f_by_pack = {f["pack"]: f for f in cat["fighters"]}
    a_by_pack = {a["pack"]: a for a in cat["assists"]}
    m_by_pack = {m["pack"]: m for m in cat["maps"]}

    for fpack in ("ichigo", "naruto", "sasuke", "rukia", "byakuya", "kakashi"):
        assert fpack in f_by_pack
        assert f_by_pack[fpack]["extracted"] is True

    for apack in ("kon", "naruto", "sakura", "yoruichi"):
        assert apack in a_by_pack
        assert a_by_pack[apack]["extracted"] is True

    for mpack in ("xianshi", "muyecun", "shuangji", "pubu"):
        assert mpack in m_by_pack
        assert m_by_pack[mpack]["extracted"] is True


def test_starter_fighters_atlases_valid_and_no_loose_pngs():
    for fpack in ("ichigo", "naruto", "sasuke", "rukia", "byakuya", "kakashi"):
        fdir = BVN_RES / "Fighters" / fpack
        data_path = fdir / "data.json"
        assert data_path.exists()
        data = json.loads(data_path.read_text(encoding="utf-8"))
        assert len(data["variants"]) >= 1
        assert len(data["mcs"]) >= 1

        # Verify no loose frame_*.png left anywhere under BVN/Fighters/<pack>
        loose = list(fdir.rglob("frame_*.png"))
        assert not loose, f"Loose frames remained in {fpack}: {loose[:5]}"

        # Verify each variant mc resolves to valid atlas PNGs and UV bounds fit texture
        for mc_cid, mc in data["mcs"].items():
            mc_dir = fdir / f"mc_{mc_cid}"
            pages = {}
            for idx, pg in enumerate(mc["atlases"]):
                ap = mc_dir / pg["file"]
                assert ap.exists()
                with Image.open(ap) as im:
                    w, h = im.size
                assert w <= 2048 and h <= 2048
                pages[idx] = (w, h)
            assert len(mc["frames"]) >= 20
            labels = {lbl for fr in mc["frames"] for lbl in fr.get("labels", [])}
            assert "站立" in labels, f"{fpack} mc_{mc_cid} missing idle label"
            for sp in mc["sprites"]:
                pw, ph = pages[sp["p"]]
                assert 0 <= sp["x"] and sp["x"] + sp["w"] <= pw
                assert 0 <= sp["y"] and sp["y"] + sp["h"] <= ph


def test_starter_assists_and_maps_valid():
    for apack in ("kon", "naruto", "sakura", "yoruichi"):
        adir = BVN_RES / "Assists" / apack
        data = json.loads((adir / "data.json").read_text(encoding="utf-8"))
        assert len(data["main"]["frames"]) >= 10
        assert not list(adir.rglob("frame_*.png"))

    for mpack in ("xianshi", "muyecun", "shuangji", "pubu"):
        mdir = BVN_RES / "Maps" / mpack
        data = json.loads((mdir / "data.json").read_text(encoding="utf-8"))
        assert "bg" in data["layers"] or "map" in data["layers"]
        assert len(data["floors"]) >= 1
        for lname in data["layers"]:
            assert (mdir / f"{lname}.png").exists()


def test_lightweight_audio_fonts_and_configs_present():
    assert (BVN_RES / "Font/font1.png").exists()
    assert (BVN_RES / "Font/font1.xml").exists()
    assert (BVN_RES / "Audio/sounds/step1.mp3").exists()
    assert len(list((BVN_RES / "Audio/bgm").rglob("*.mp3"))) >= 20
    for cfg in ("packs.json", "select.json", "mission.json", "language.json", "language_zh-CN.json"):
        assert (BVN_RES / "Data/config" / cfg).exists()


def test_flash_effects_catalog_atlases_and_sfx():
    eff_path = BVN_RES / "Effects/data.json"
    assert eff_path.exists(), f"Missing {eff_path}"
    data = json.loads(eff_path.read_text(encoding="utf-8"))
    assert len(data["clips"]) >= 45
    assert len(data["sounds"]) >= 30

    pages = {}
    for idx, pg in enumerate(data["atlases"]):
        ap = BVN_RES / "Effects" / pg["file"]
        assert ap.exists(), f"Missing effect atlas {ap}"
        with Image.open(ap) as im:
            w, h = im.size
        assert w <= 2048 and h <= 2048
        pages[idx] = (w, h)

    for sp in data["sprites"]:
        pw, ph = pages[sp["p"]]
        assert 0 <= sp["x"] and sp["x"] + sp["w"] <= pw
        assert 0 <= sp["y"] and sp["y"] + sp["h"] <= ph

    sfx_files = list((BVN_RES / "Audio/effects").glob("*.mp3"))
    assert len(sfx_files) >= 31, f"Expected >=31 effect mp3s, got {len(sfx_files)}"


def test_official_ui_manifest_and_sfx():
    man_path = BVN_RES / "UI/manifest.json"
    assert man_path.exists(), f"Missing {man_path}"
    man = json.loads(man_path.read_text(encoding="utf-8"))
    assets = man["assets"]
    assert len(assets) >= 90
    for rel in assets:
        assert (BVN_RES / "UI" / rel).exists(), f"Missing UI asset {rel}"

    ui_audio_dir = BVN_RES / "Audio/ui"
    for sym in ("snd_menu1", "snd_menu2", "snd_menu5", "snd_ko", "snd_ko_bs", "snd_over_hit", "snd_gameover", "snd_ghost_jump"):
        assert (ui_audio_dir / f"{sym}.mp3").exists(), f"Missing UI SFX {sym}.mp3"


def test_starter_assets_size_budget():
    total_bytes = sum(p.stat().st_size for p in BVN_RES.rglob("*") if p.is_file())
    assert total_bytes < 120 * 1024 * 1024, f"Assets exceeded 120 MB: {total_bytes}"
