#!/usr/bin/env python3
"""Compare two LEVEL captures of the same frozen moment (prompts 1 & 10).

The Editor capture command (Tools/Wayfinder/Capture/*) writes a PNG plus a
JSON manifest per LEVEL. This tool is the "look at both yourself" step made
repeatable:

  * pair validity — same momentId, same seed, same gameplayFingerprint,
    different LEVELs (mirrors VisualCaptureManifests.ValidatePair in C#);
  * visibility — mean absolute difference and the fraction of materially
    changed pixels (threshold 16/255), with the same half-second rule as
    C# (visible when >=2% of pixels changed AND mean abs diff >= 0.005);
  * a side-by-side PNG for human inspection.

Exit codes: 0 = valid pair + visibly different, 2 = invalid pair,
3 = valid pair but no visible difference (strengthen the LEVEL), 1 = error.

Usage:
    python3 Tools/Build/compare_screenshots.py A.png B.png \
        --manifest-a A.json --manifest-b B.json \
        [--out-side-by-side side-by-side.png] [--json-out verdict.json]
    python3 Tools/Build/compare_screenshots.py --self-test

PNG decoding supports 8-bit RGB/RGBA non-interlaced files (all filter
types). Encoding for the side-by-side uses filter-0 rows, stdlib only.
"""
from __future__ import annotations

import argparse
import json
import struct
import sys
import zlib

PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
THRESHOLD_BYTE = 16
VISIBLE_FRACTION = 0.02
VISIBLE_MEAN = 0.005


def _chunk(kind: bytes, data: bytes) -> bytes:
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)


def encode_png_rgba(width: int, height: int, rows_top_down: list[bytes]) -> bytes:
    """Encode RGBA8 rows (top row first, filter type 0) as a PNG."""
    if len(rows_top_down) != height:
        raise ValueError(f"expected {height} rows, got {len(rows_top_down)}")
    raw = bytearray()
    for row in rows_top_down:
        if len(row) != width * 4:
            raise ValueError(f"row length {len(row)} != {width * 4}")
        raw.append(0)
        raw.extend(row)
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    return PNG_SIGNATURE + _chunk(b"IHDR", header) + _chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + _chunk(b"IEND", b"")


def decode_png_rgba(data: bytes) -> tuple[int, int, list[bytes]]:
    """Decode an 8-bit RGB/RGBA non-interlaced PNG to (width, height, RGBA rows top-down)."""
    if not data.startswith(PNG_SIGNATURE):
        raise ValueError("not a PNG")
    pos = len(PNG_SIGNATURE)
    width = height = bit_depth = color_type = interlace = None
    idat = bytearray()
    while pos + 8 <= len(data):
        (length,) = struct.unpack(">I", data[pos:pos + 4])
        kind = data[pos + 4:pos + 8]
        payload = data[pos + 8:pos + 8 + length]
        if kind == b"IHDR":
            width, height, bit_depth, color_type, _comp, _filt, interlace = struct.unpack(">IIBBBBB", payload)
        elif kind == b"IDAT":
            idat.extend(payload)
        elif kind == b"IEND":
            break
        pos += 12 + length
    if width is None:
        raise ValueError("missing IHDR")
    if bit_depth != 8 or color_type not in (2, 6) or interlace != 0:
        raise ValueError(f"unsupported PNG (bitDepth={bit_depth}, colorType={color_type}, interlace={interlace}); need 8-bit RGB/RGBA non-interlaced")
    channels = 4 if color_type == 6 else 3
    stride = width * channels
    raw = zlib.decompress(bytes(idat))
    expected = (stride + 1) * height
    if len(raw) < expected:
        raise ValueError(f"truncated PNG pixel data ({len(raw)} < {expected})")

    rows: list[bytes] = []
    prev = bytearray(stride)
    offset = 0
    for _y in range(height):
        filter_type = raw[offset]
        offset += 1
        line = bytearray(raw[offset:offset + stride])
        offset += stride
        if filter_type == 0:
            pass
        elif filter_type == 1:  # Sub
            for i in range(channels, stride):
                line[i] = (line[i] + line[i - channels]) & 0xFF
        elif filter_type == 2:  # Up
            for i in range(stride):
                line[i] = (line[i] + prev[i]) & 0xFF
        elif filter_type == 3:  # Average
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                line[i] = (line[i] + ((left + prev[i]) // 2)) & 0xFF
        elif filter_type == 4:  # Paeth
            for i in range(stride):
                a = line[i - channels] if i >= channels else 0
                b = prev[i]
                c = prev[i - channels] if i >= channels else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pred = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[i] = (line[i] + pred) & 0xFF
        else:
            raise ValueError(f"unsupported PNG filter type {filter_type}")
        if channels == 4:
            rows.append(bytes(line))
        else:
            rgba = bytearray(width * 4)
            for x in range(width):
                rgba[x * 4:x * 4 + 4] = line[x * 3:x * 3 + 3] + b"\xff"
            rows.append(bytes(rgba))
        prev = line
    return width, height, rows


def compare_rgba(rows_a: list[bytes], rows_b: list[bytes], width: int, height: int,
                 threshold: int = THRESHOLD_BYTE) -> dict:
    """Metrics mirroring VisualCaptureCompare.Compare in C#."""
    if len(rows_a) != height or len(rows_b) != height:
        raise ValueError("row count does not match height")
    total_abs = 0
    changed = 0
    max_diff = 0
    for row_a, row_b in zip(rows_a, rows_b):
        if len(row_a) != len(row_b):
            raise ValueError("row length mismatch between captures")
        pixel_max = 0
        for i in range(0, len(row_a), 4):
            m = 0
            for c in range(4):
                d = abs(row_a[i + c] - row_b[i + c])
                total_abs += d
                if d > m:
                    m = d
            if m > pixel_max:
                pixel_max = m
            if m > threshold:
                changed += 1
        if pixel_max > max_diff:
            max_diff = pixel_max
    pixels = width * height
    mean = total_abs / (pixels * 4 * 255.0) if pixels else 0.0
    fraction = changed / pixels if pixels else 0.0
    return {
        "pixelCount": pixels,
        "meanAbsoluteDifference": mean,
        "fractionPixelsChanged": fraction,
        "maxChannelDifference": max_diff / 255.0,
        "isVisiblyDifferent": fraction >= VISIBLE_FRACTION and mean >= VISIBLE_MEAN,
    }


def validate_pair(manifest_a: dict | None, manifest_b: dict | None) -> list[str]:
    """Mirrors VisualCaptureManifests.ValidatePair in C#."""
    errors: list[str] = []
    if manifest_a is None or manifest_b is None:
        return ["both manifests are required"]
    if manifest_a.get("momentId") != manifest_b.get("momentId"):
        errors.append(f"moment mismatch: {manifest_a.get('momentId')} vs {manifest_b.get('momentId')}")
    if manifest_a.get("seed") != manifest_b.get("seed"):
        errors.append("seed mismatch: visuals must be seeded identically")
    if manifest_a.get("level") == manifest_b.get("level"):
        errors.append(f"both captures are LEVEL {manifest_a.get('level')}; a comparison needs two different levels")
    if manifest_a.get("gameplayFingerprint") != manifest_b.get("gameplayFingerprint"):
        errors.append("gameplay fingerprint mismatch: something other than rendering changed")
    if not manifest_a.get("gameplayFingerprint") or not manifest_b.get("gameplayFingerprint"):
        errors.append("gameplay fingerprint missing")
    return errors


def side_by_side(width: int, height: int, rows_a: list[bytes], rows_b: list[bytes]) -> bytes:
    rows = [a + b"\x00\x00\x00\xff" + b for a, b in zip(rows_a, rows_b)]
    return encode_png_rgba(width * 2 + 1, height, rows)


def load_manifest(path: str | None) -> dict | None:
    if not path:
        return None
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


def compare_files(path_a: str, path_b: str, manifest_a: dict | None, manifest_b: dict | None,
                  out_side_by_side: str | None) -> tuple[dict, int]:
    with open(path_a, "rb") as fh:
        wa, ha, rows_a = decode_png_rgba(fh.read())
    with open(path_b, "rb") as fh:
        wb, hb, rows_b = decode_png_rgba(fh.read())
    if (wa, ha) != (wb, hb):
        verdict = {"status": "INVALID PAIR", "errors": [f"size mismatch: {wa}x{ha} vs {wb}x{hb}"]}
        return verdict, 2

    errors = validate_pair(manifest_a, manifest_b) if (manifest_a is not None or manifest_b is not None) else []
    metrics = compare_rgba(rows_a, rows_b, wa, ha)
    level_a = manifest_a.get("level") if manifest_a else "?"
    level_b = manifest_b.get("level") if manifest_b else "?"
    result: dict = {"metrics": metrics, "levelA": level_a, "levelB": level_b}
    if errors:
        result["status"] = "INVALID PAIR"
        result["errors"] = errors
        return result, 2
    if out_side_by_side:
        with open(out_side_by_side, "wb") as fh:
            fh.write(side_by_side(wa, ha, rows_a, rows_b))
        result["sideBySide"] = out_side_by_side
    if metrics["isVisiblyDifferent"]:
        result["status"] = "PASS"
        result["message"] = (f"LEVEL {level_a} vs LEVEL {level_b} differs visibly "
                             f"(mean abs diff {metrics['meanAbsoluteDifference']:.4f}, "
                             f"{metrics['fractionPixelsChanged'] * 100:.1f}% pixels changed).")
        return result, 0
    result["status"] = "NO VISIBLE DIFFERENCE"
    result["message"] = (f"LEVEL {level_a} vs LEVEL {level_b} would not read in half a second — "
                         "make it stronger or accept it as a no-op.")
    return result, 3


def self_test() -> int:
    width, height = 16, 16
    black = [bytes(width * 4)] * height
    white = [b"\xff" * (width * 4)] * height
    png_black = encode_png_rgba(width, height, black)
    w2, h2, rows = decode_png_rgba(png_black)
    assert (w2, h2) == (width, height) and rows == black, "PNG round-trip failed"
    assert not compare_rgba(rows, rows, width, height)["isVisiblyDifferent"]
    diff = compare_rgba(black, white, width, height)
    assert diff["isVisiblyDifferent"] and diff["fractionPixelsChanged"] == 1.0
    ma = {"momentId": "m", "level": 0, "seed": 1, "gameplayFingerprint": "abc"}
    mb = {"momentId": "m", "level": 9, "seed": 1, "gameplayFingerprint": "abc"}
    assert validate_pair(ma, mb) == []
    mb_bad = dict(mb, gameplayFingerprint="xyz")
    assert validate_pair(ma, mb_bad), "fingerprint mismatch must be caught"
    sheet = side_by_side(width, height, black, white)
    sw, sh, _ = decode_png_rgba(sheet)
    assert (sw, sh) == (width * 2 + 1, height)
    print("compare_screenshots self-test: OK")
    return 0


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("png_a", nargs="?")
    parser.add_argument("png_b", nargs="?")
    parser.add_argument("--manifest-a")
    parser.add_argument("--manifest-b")
    parser.add_argument("--out-side-by-side")
    parser.add_argument("--json-out")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if not args.png_a or not args.png_b:
        parser.error("two PNG captures are required (or --self-test)")
    try:
        result, code = compare_files(args.png_a, args.png_b,
                                     load_manifest(args.manifest_a),
                                     load_manifest(args.manifest_b),
                                     args.out_side_by_side)
    except (OSError, ValueError, json.JSONDecodeError) as ex:
        print(f"compare_screenshots: ERROR: {ex}", file=sys.stderr)
        return 1
    print(result.get("status", "?") + (": " + result["message"] if "message" in result else ""))
    if "errors" in result:
        for e in result["errors"]:
            print("  ERROR:", e)
    if args.json_out:
        with open(args.json_out, "w", encoding="utf-8") as fh:
            json.dump(result, fh, indent=2)
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
