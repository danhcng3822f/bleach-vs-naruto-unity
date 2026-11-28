#!/usr/bin/env python3
"""Static Unity 6 project & C# integrity verifier (runs without Unity Editor / .NET SDK)."""

from __future__ import annotations

import json
import re
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
UNITY = ROOT / "unity"
ASSETS = UNITY / "Assets"
CORE_DIR = ASSETS / "Scripts/Core"
UNITY_DIR = ASSETS / "Scripts/Unity"
EDITOR_DIR = ASSETS / "Editor"
RES_BVN = ASSETS / "Resources/BVN"

SCRIPT_META_NS = uuid.UUID("7e45f12c-84a9-4a1d-b0f5-37000c800001")


def write_missing_script_and_folder_metas() -> int:
    """Create deterministic .meta files for folders and .cs scripts if missing."""
    created = 0
    # Folders under Assets
    dirs = [ASSETS / "Scenes", ASSETS / "Scripts", CORE_DIR, UNITY_DIR, EDITOR_DIR, ASSETS / "Resources", RES_BVN]
    for sub in RES_BVN.rglob("*"):
        if sub.is_dir():
            dirs.append(sub)
    for d in dirs:
        meta = Path(str(d) + ".meta")
        if d.exists() and not meta.exists():
            guid = uuid.uuid5(SCRIPT_META_NS, "folder:" + d.relative_to(UNITY).as_posix()).hex
            meta.write_text(
                f"fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
                encoding="utf-8",
            )
            created += 1

    # C# scripts
    for cs in sorted(ASSETS.rglob("*.cs")):
        meta = Path(str(cs) + ".meta")
        if not meta.exists():
            guid = uuid.uuid5(SCRIPT_META_NS, "cs:" + cs.relative_to(UNITY).as_posix()).hex
            meta.write_text(
                f"fileFormatVersion: 2\nguid: {guid}\nMonoImporter:\n  externalObjects: {{}}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {{instanceID: 0}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
                encoding="utf-8",
            )
            created += 1

    # Shader assets
    for sh in sorted(ASSETS.rglob("*.shader")):
        meta = Path(str(sh) + ".meta")
        if not meta.exists():
            guid = uuid.uuid5(SCRIPT_META_NS, "shader:" + sh.relative_to(UNITY).as_posix()).hex
            meta.write_text(
                f"fileFormatVersion: 2\nguid: {guid}\nShaderImporter:\n  externalObjects: {{}}\n  defaultTextures: []\n  nonModifiableTextures: []\n  preprocessorOverride: 0\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
                encoding="utf-8",
            )
            created += 1
    return created


def check_cs_delimiters(path: Path) -> list[str]:
    """Verify balanced braces, parens, brackets, strings, and comments in C# source."""
    text = path.read_text(encoding="utf-8")
    errors: list[str] = []
    stack: list[tuple[str, int]] = []
    pairs = {"{": "}", "(": ")", "[": "]"}
    closing = {"}": "{", ")": "(", "]": "["}
    i = 0
    n = len(text)
    line = 1
    while i < n:
        c = text[i]
        if c == "\n":
            line += 1
            i += 1
            continue
        # Line comment
        if c == "/" and i + 1 < n and text[i + 1] == "/":
            nl = text.find("\n", i)
            i = n if nl == -1 else nl
            continue
        # Block comment
        if c == "/" and i + 1 < n and text[i + 1] == "*":
            end = text.find("*/", i + 2)
            if end == -1:
                errors.append(f"{path}:{line}: Unclosed block comment")
                break
            line += text[i:end].count("\n")
            i = end + 2
            continue
        # Verbatim / interpolated / regular strings & chars
        if c == '"' or (c == '$' and i + 1 < n and text[i + 1] == '"') or (c == '@' and i + 1 < n and text[i + 1] == '"'):
            verbatim = c == '@' or (c == '$' and i + 2 < n and text[i + 1:i + 3] == '@"')
            if c in ('$', '@'):
                i += 2 if verbatim and c == '$' else 1
            i += 1
            while i < n:
                ch = text[i]
                if ch == "\n":
                    line += 1
                    if not verbatim:
                        errors.append(f"{path}:{line}: Unclosed string literal")
                        break
                if verbatim:
                    if ch == '"' and i + 1 < n and text[i + 1] == '"':
                        i += 2
                        continue
                    if ch == '"':
                        i += 1
                        break
                else:
                    if ch == "\\" and i + 1 < n:
                        i += 2
                        continue
                    if ch == '"':
                        i += 1
                        break
                i += 1
            continue
        if c == "'":
            i += 1
            while i < n:
                ch = text[i]
                if ch == "\\" and i + 1 < n:
                    i += 2
                    continue
                if ch == "'":
                    i += 1
                    break
                i += 1
            continue
        if c in pairs:
            stack.append((c, line))
        elif c in closing:
            if not stack or stack[-1][0] != closing[c]:
                errors.append(f"{path}:{line}: Unexpected '{c}'")
            else:
                stack.pop()
        i += 1
    for ch, ln in stack:
        errors.append(f"{path}:{ln}: Unclosed '{ch}'")
    return errors


def main() -> int:
    created = write_missing_script_and_folder_metas()
    if created:
        print(f"Created {created} deterministic .meta files.")

    errors: list[str] = []

    # 1. ProjectVersion & EditorBuildSettings
    pv = (UNITY / "ProjectSettings/ProjectVersion.txt").read_text(encoding="utf-8")
    if "6000.0.62f1" not in pv:
        errors.append("ProjectVersion.txt must specify 6000.0.62f1")

    ebs = (UNITY / "ProjectSettings/EditorBuildSettings.asset").read_text(encoding="utf-8")
    if "Assets/Scenes/Main.unity" not in ebs:
        errors.append("EditorBuildSettings.asset must reference Assets/Scenes/Main.unity")

    # 2. Scene GUID consistency
    main_scene_meta = (ASSETS / "Scenes/Main.unity.meta").read_text(encoding="utf-8")
    m_scene_guid = re.search(r"guid:\s*([0-9a-f]{32})", main_scene_meta)
    if not m_scene_guid or m_scene_guid.group(1) not in ebs:
        errors.append("EditorBuildSettings.asset GUID does not match Main.unity.meta")

    root_cs_meta = (UNITY_DIR / "BvnGameRoot.cs.meta").read_text(encoding="utf-8")
    m_root_guid = re.search(r"guid:\s*([0-9a-f]{32})", root_cs_meta)
    main_scene = (ASSETS / "Scenes/Main.unity").read_text(encoding="utf-8")
    if not m_root_guid or m_root_guid.group(1) not in main_scene:
        errors.append("Main.unity MonoBehaviour m_Script GUID does not match BvnGameRoot.cs.meta")

    # 3. C# checks across Core, Unity, Editor
    cs_files = sorted(ASSETS.rglob("*.cs"))
    if not cs_files:
        errors.append("No C# scripts found")

    for cs in cs_files:
        text = cs.read_text(encoding="utf-8")
        errors.extend(check_cs_delimiters(cs))

        rel = cs.relative_to(ASSETS).as_posix()
        if rel.startswith("Scripts/Core/"):
            if re.search(r"\busing\s+UnityEngine\b", text):
                errors.append(f"{rel}: Pure Core must not reference UnityEngine")
            if re.search(r"\busing\s+UnityEditor\b", text):
                errors.append(f"{rel}: Pure Core must not reference UnityEditor")
        if rel.startswith("Scripts/Unity/"):
            if re.search(r"\busing\s+UnityEditor\b", text):
                errors.append(f"{rel}: Runtime Unity layer must not reference UnityEditor")
            if "Arial.ttf" in text:
                errors.append(f"{rel}: Use LegacyRuntime.ttf instead of removed Arial.ttf in Unity 6")
            if re.search(r"\bFindObjectOfType\b", text):
                errors.append(f"{rel}: Use FindFirstObjectByType instead of obsolete FindObjectOfType")

        # Validate static Resources.Load literal strings exist
        for m in re.finditer(r'Resources\.Load<[^>]+>\("([^"$]+)"\)', text):
            res_rel = m.group(1)
            matches = list((ASSETS / "Resources").glob(res_rel + ".*")) + list((ASSETS / "Resources").glob(res_rel))
            matches = [p for p in matches if not p.name.endswith(".meta")]
            if not matches:
                errors.append(f"{rel}: Resources.Load(\"{res_rel}\") target does not exist under Assets/Resources")

    # 4. Meta & GUID uniqueness checks across Assets
    guids: dict[str, Path] = {}
    for item in sorted(ASSETS.rglob("*")):
        if item.name.endswith(".meta") or item.name.startswith("."):
            continue
        mp = Path(str(item) + ".meta")
        if not mp.exists():
            errors.append(f"Missing .meta file for {item.relative_to(UNITY)}")
            continue
        m = re.search(r"guid:\s*([0-9a-f]{32})", mp.read_text(encoding="utf-8", errors="ignore"))
        if not m:
            errors.append(f"Invalid GUID in {mp.relative_to(UNITY)}")
            continue
        g = m.group(1)
        if g in guids:
            errors.append(f"Duplicate GUID {g} in {mp.relative_to(UNITY)} and {guids[g].relative_to(UNITY)}")
        guids[g] = mp

    # 5. Validate all JSON files under Resources/BVN
    json_count = 0
    for jf in sorted(RES_BVN.rglob("*.json")):
        json_count += 1
        try:
            json.loads(jf.read_text(encoding="utf-8"))
        except Exception as exc:
            errors.append(f"Invalid JSON {jf.relative_to(ROOT)}: {exc}")

    if errors:
        print(f"VERIFICATION FAILED ({len(errors)} errors):")
        for e in errors[:50]:
            print("  -", e)
        return 1

    print(
        f"VERIFICATION PASSED: cs_files={len(cs_files)}, metas_unique={len(guids)}, "
        f"json_valid={json_count}, errors=0"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
