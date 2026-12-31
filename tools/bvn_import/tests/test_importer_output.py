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

    extracted_f = [f for f in cat["fighters"] if f["extracted"]]
    extracted_a = [a for a in cat["assists"] if a["extracted"]]
    extracted_m = [m for m in cat["maps"] if m["extracted"]]
    assert len(extracted_f) == 58, f"Expected 58 extracted fighters, got {len(extracted_f)}"
    assert len(extracted_a) == 42, f"Expected 42 extracted assists, got {len(extracted_a)}"
    assert len(extracted_m) == 19, f"Expected 19 extracted maps, got {len(extracted_m)}"

    for f in cat["fighters"]:
        for v in f["variants"]:
            assert v.get("nameEn"), f"Missing nameEn for fighter {v['id']}"
    for a in cat["assists"]:
        for v in a["variants"]:
            assert v.get("nameEn"), f"Missing nameEn for assist {v['id']}"
    for m in cat["maps"]:
        assert m.get("nameEn"), f"Missing nameEn for map {m['id']}"


def test_starter_fighters_atlases_valid_and_no_loose_pngs():
    f_root = BVN_RES / "Fighters"
    fighter_dirs = sorted(d for d in f_root.iterdir() if d.is_dir())
    assert len(fighter_dirs) == 58, f"Expected 58 fighter dirs, got {len(fighter_dirs)}"

    for fdir in fighter_dirs:
        fpack = fdir.name
        data_path = fdir / "data.json"
        assert data_path.exists(), f"Missing {data_path}"
        data = json.loads(data_path.read_text(encoding="utf-8"))
        assert len(data["variants"]) >= 1
        assert len(data["mcs"]) >= 1

        loose = list(fdir.rglob("frame_*.png"))
        assert not loose, f"Loose frames remained in {fpack}: {loose[:5]}"

        variant_mc_ids = {str(v["mcId"]) for v in data["variants"]}
        for mc_cid, mc in data["mcs"].items():
            mc_dir = fdir / f"mc_{mc_cid}"
            pages = {}
            for idx, pg in enumerate(mc["atlases"]):
                ap = mc_dir / pg["file"]
                assert ap.exists(), f"Missing atlas {ap}"
                with Image.open(ap) as im:
                    w, h = im.size
                assert w <= 2048 and h <= 2048, f"Atlas {ap} exceeds 2048px: {w}x{h}"
                pages[idx] = (w, h)
            assert len(mc["frames"]) >= 10, f"{fpack} mc_{mc_cid} too few frames: {len(mc['frames'])}"
            if mc_cid in variant_mc_ids and not fpack.startswith("dog"):
                labels = {lbl for fr in mc["frames"] for lbl in fr.get("labels", [])}
                assert "站立" in labels, f"{fpack} mc_{mc_cid} missing idle label"
            for sp in mc["sprites"]:
                pw, ph = pages[sp["p"]]
                assert 0 <= sp["x"] and sp["x"] + sp["w"] <= pw
                assert 0 <= sp["y"] and sp["y"] + sp["h"] <= ph

    for extra_pack in ("byakuya", "sasuke_susanoo", "obito_old", "ulquiorra_old"):
        d = json.loads((f_root / extra_pack / "data.json").read_text(encoding="utf-8"))
        assert len(d.get("frameForms", {})) >= 2, f"{extra_pack} missing extra frameForms"


def test_starter_assists_and_maps_valid():
    a_root = BVN_RES / "Assists"
    assist_dirs = sorted(d for d in a_root.iterdir() if d.is_dir())
    assert len(assist_dirs) == 42, f"Expected 42 assist dirs, got {len(assist_dirs)}"
    for adir in assist_dirs:
        data = json.loads((adir / "data.json").read_text(encoding="utf-8"))
        assert len(data["main"]["frames"]) >= 5, f"Assist {adir.name} too few frames"
        assert not list(adir.rglob("frame_*.png"))

    m_root = BVN_RES / "Maps"
    map_dirs = sorted(d for d in m_root.iterdir() if d.is_dir() and d.name != "Previews")
    assert len(map_dirs) == 19, f"Expected 19 map dirs, got {len(map_dirs)}"
    for mdir in map_dirs:
        data = json.loads((mdir / "data.json").read_text(encoding="utf-8"))
        assert "bg" in data["layers"] or "map" in data["layers"], f"Map {mdir.name} has no layers"
        for lname in data["layers"]:
            assert (mdir / f"{lname}.png").exists(), f"Map {mdir.name} missing {lname}.png"


def test_lightweight_audio_fonts_and_configs_present():
    assert (BVN_RES / "Font/font1.png").exists()
    assert (BVN_RES / "Font/font1.xml").exists()
    assert (BVN_RES / "Audio/sounds/step1.mp3").exists()
    assert len(list((BVN_RES / "Audio/bgm").rglob("*.mp3"))) >= 20
    for cfg in ("packs.json", "select.json", "mission.json", "language.json", "language_zh-CN.json", "language_en.json"):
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
    assert len(assets) >= 150
    for rel in assets:
        assert (BVN_RES / "UI" / rel).exists(), f"Missing UI asset {rel}"
    for required in (
        "title_cover_bg.png", "title_logo.png", "logo_5dplay.png",
        "menu_btn_bg.png", "menu_btn_active_bg.png",
        "select_slot_idle.png", "select_chosen_slot.png", "select_map_frame.png", "select_map_title.png",
        "loading_fight_bg.png", "loading_select_ui.png", "loading_order_1.png",
        "continue_bg.png", "gameover_bg.png", "congratulations_bg.png", "win_all_banner.png",
        "howtoplay_bg.png", "setting_keyset_bg.png", "setting_key_dialog.png",
        "fight_win_orb_bleach.png", "fight_win_orb_naruto.png",
        "fight_round_1.png", "fight_round_5.png", "fight_banner_final.png", "fight_banner_draw.png",
    ):
        assert required in assets, f"Missing required Flash UI asset {required}"

    ui_audio_dir = BVN_RES / "Audio/ui"
    for sym in ("snd_menu1", "snd_menu2", "snd_menu5", "snd_ko", "snd_ko_bs", "snd_over_hit", "snd_gameover", "snd_ghost_jump"):
        assert (ui_audio_dir / f"{sym}.mp3").exists(), f"Missing UI SFX {sym}.mp3"


def test_starter_assets_size_budget():
    total_bytes = sum(p.stat().st_size for p in BVN_RES.rglob("*") if p.is_file())
    assert total_bytes < 450 * 1024 * 1024, f"Assets exceeded 450 MB: {total_bytes}"
