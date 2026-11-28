"""CLI entry point for our pure-Python SWF decompiler."""

from __future__ import annotations

import argparse
import json
from pathlib import Path

from .extractors import dump_report, extract_images, extract_nested_swfs, extract_sounds
from .swf_parser import parse_swf


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Pure-Python SWF Decompiler & Extractor")
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_rep = sub.add_parser("inspect", help="Print JSON summary of SWF tags, symbols, assets, and DoABC classes")
    p_rep.add_argument("swf", type=Path)

    p_ext = sub.add_parser("extract", help="Extract images, sounds, and/or nested SWFs from an SWF")
    p_ext.add_argument("swf", type=Path)
    p_ext.add_argument("-o", "--out", type=Path, required=True)
    p_ext.add_argument("--images", action="store_true")
    p_ext.add_argument("--sounds", action="store_true")
    p_ext.add_argument("--nested", action="store_true")
    p_ext.add_argument("--all", action="store_true")

    args = parser.parse_args(argv)
    swf = parse_swf(args.swf)

    if args.cmd == "inspect":
        print(json.dumps(dump_report(swf), ensure_ascii=False, indent=2))
        return 0

    if args.cmd == "extract":
        do_all = args.all or not (args.images or args.sounds or args.nested)
        summary: dict[str, object] = {}
        if do_all or args.images:
            summary["images"] = extract_images(swf, args.out / "images")
        if do_all or args.sounds:
            summary["sounds"] = extract_sounds(swf, args.out / "sounds")
        if do_all or args.nested:
            summary["nested"] = extract_nested_swfs(swf, args.out / "nested")
        print(json.dumps(summary, ensure_ascii=False, indent=2))
        return 0

    return 1
