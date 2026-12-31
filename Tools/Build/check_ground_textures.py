#!/usr/bin/env python3
"""Gate: every shipped ground texture is small enough, correctly named, and legal (Phase G2).

Checks, in order, for each file under ``Assets/Wayfinder/Resources/Textures/``:

1. **Size.** Its real pixel dimensions (read from the PNG/JPEG/TGA header — no Pillow) must be at or below
   ``GroundTextureRules.MaxTexturePixels`` (1024). A 2K map is a memory bug on a Moto G45, not a style choice.
2. **Name.** It must be ``<ground material id>_albedo|_normal|_roughness``, where the material ids are parsed
   out of ``Scripts/Core/PbrGroundShaderRules.cs``. A texture with any other name silently never loads, so
   it is treated as an error rather than a harmless stray file.
3. **Provenance.** ``Docs/ASSET_MANIFEST.csv`` must carry a ``tex.<slot>`` row with license exactly
   ``CC0 1.0`` (LEGAL-01), an absolute download URL, and a SHA-256 that matches the file on disk.

The folder currently holds only a README, so the gate passes with zero textures — which is the point: it is
wired now, so the first texture anyone adds is checked.

Usage::

    python3 Tools/Build/check_ground_textures.py
    python3 Tools/Build/check_ground_textures.py --verbose
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import os
import re
import struct
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEXTURE_ROOT = os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Textures")
MANIFEST = os.path.join(ROOT, "Docs", "ASSET_MANIFEST.csv")
GROUND_RULES = os.path.join(ROOT, "Assets", "Wayfinder", "Scripts", "Core", "PbrGroundShaderRules.cs")

ALLOWED_LICENSE = "CC0 1.0"
MAX_PIXELS = 1024
MAP_SUFFIXES = ("_albedo", "_normal", "_roughness")
IMAGE_EXTENSIONS = (".png", ".jpg", ".jpeg", ".tga")
# Localization/UI may legitimately add non-ground images later; only the ground folder is gated here.
IGNORED_FILES = ("README.txt", ".gitkeep")


# ------------------------------------------------------------------------------------------ image headers


def png_size(data):
    if len(data) < 24 or data[:8] != b"\x89PNG\r\n\x1a\n" or data[12:16] != b"IHDR":
        return None
    return struct.unpack(">II", data[16:24])


def jpeg_size(data):
    if len(data) < 4 or data[:2] != b"\xff\xd8":
        return None
    i = 2
    while i + 9 < len(data):
        if data[i] != 0xFF:
            i += 1
            continue
        marker = data[i + 1]
        if marker in (0xD8, 0xD9) or 0xD0 <= marker <= 0xD7:
            i += 2
            continue
        length = struct.unpack(">H", data[i + 2:i + 4])[0]
        # SOF0..SOF15 except DHT(C4), JPG(C8) and DAC(CC) carry the frame size.
        if 0xC0 <= marker <= 0xCF and marker not in (0xC4, 0xC8, 0xCC):
            height, width = struct.unpack(">HH", data[i + 5:i + 9])
            return width, height
        i += 2 + length
    return None


def tga_size(data):
    if len(data) < 18:
        return None
    footer = data[-26:-18] if len(data) >= 26 else b""
    if footer != b"TRUEVISION-XFILE":
        return None
    width, height = struct.unpack("<HH", data[12:16])
    return width, height


def image_size(path):
    """Returns (width, height) or None when the format is not recognised."""
    with open(path, "rb") as handle:
        data = handle.read(64 * 1024)
    suffix = os.path.splitext(path)[1].lower()
    if suffix == ".png":
        return png_size(data)
    if suffix in (".jpg", ".jpeg"):
        return jpeg_size(data)
    if suffix == ".tga":
        return tga_size(data)
    return None


def sha256_of(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(65536), b""):
            digest.update(chunk)
    return digest.hexdigest()


# ----------------------------------------------------------------------------------- code-driven tables


def ground_material_ids(source_path=GROUND_RULES):
    """Reads GroundSurfaceIds out of the C# rule so the gate and the game cannot disagree."""
    with open(source_path, "r", encoding="utf-8") as handle:
        source = handle.read()
    match = re.search(r"GroundSurfaceIds\s*=\s*\{(.*?)\};", source, re.S)
    if not match:
        raise SystemExit(f"cannot find GroundSurfaceIds in {os.path.relpath(source_path, ROOT)}")
    ids = re.findall(r'"([a-z0-9_]+)"', match.group(1))
    if not ids:
        raise SystemExit("GroundSurfaceIds is empty — the slot table would accept nothing")
    return ids


def known_slots(material_ids=None):
    ids = material_ids if material_ids is not None else ground_material_ids()
    return [material_id + suffix for material_id in ids for suffix in MAP_SUFFIXES]


def slot_of(filename):
    """The slot a filename claims, without its extension."""
    return os.path.splitext(os.path.basename(filename))[0]


# ---------------------------------------------------------------------------------------- manifest rows


def manifest_rows(path=MANIFEST):
    if not os.path.exists(path):
        return {}
    with open(path, "r", encoding="utf-8", newline="") as handle:
        return {row.get("asset_id", ""): row for row in csv.DictReader(handle)}


def texture_files(root=TEXTURE_ROOT):
    found = []
    for directory, _, files in os.walk(root):
        for name in sorted(files):
            if name in IGNORED_FILES:
                continue
            found.append(os.path.join(directory, name))
    return found


def check(root=TEXTURE_ROOT, manifest_path=MANIFEST, material_ids=None):
    """Returns a list of human-readable problems. Empty means the texture set is shippable."""
    problems = []
    ids = material_ids if material_ids is not None else ground_material_ids()
    slots = set(known_slots(ids))
    rows = manifest_rows(manifest_path)

    for path in texture_files(root):
        relative = os.path.relpath(path, ROOT)
        if not path.lower().endswith(IMAGE_EXTENSIONS):
            problems.append(f"{relative}: not an image — remove it or move it out of Resources/Textures")
            continue

        slot = slot_of(path)
        if slot not in slots:
            problems.append(
                f"{relative}: '{slot}' is not a ground slot — expected one of "
                f"{', '.join(sorted(slots))[:200]}...")
            continue

        size = image_size(path)
        if size is None:
            problems.append(f"{relative}: cannot read the image header (corrupt or unsupported format)")
            continue
        width, height = size
        if width > MAX_PIXELS or height > MAX_PIXELS or width <= 0 or height <= 0:
            problems.append(f"{relative}: {width}x{height} exceeds the {MAX_PIXELS}px mobile cap")

        row = rows.get(f"tex.{slot}") or rows.get(slot)
        if row is None:
            problems.append(f"{relative}: no 'tex.{slot}' row in Docs/ASSET_MANIFEST.csv")
            continue
        license_text = (row.get("license") or "").strip()
        if license_text != ALLOWED_LICENSE:
            problems.append(
                f"{relative}: manifest license '{license_text or '(missing)'}' is not '{ALLOWED_LICENSE}' (LEGAL-01)")
        source = (row.get("source") or "").strip()
        if not source.startswith(("http://", "https://")):
            problems.append(f"{relative}: manifest source must be the exact download URL")
        blob = " ".join(str(value or "") for value in row.values())
        recorded = set(re.findall(r"\b[0-9a-f]{64}\b", blob.lower()))
        if not recorded:
            problems.append(f"{relative}: manifest row records no SHA-256")
        else:
            actual = sha256_of(path)
            if actual not in recorded:
                problems.append(f"{relative}: SHA-256 on disk is {actual[:12]}… but the manifest records "
                                f"{', '.join(sorted(value[:12] + '…' for value in recorded))}")
    return problems


def main(argv=None):
    parser = argparse.ArgumentParser(description="Validate shipped ground textures (Phase G2).")
    parser.add_argument("--verbose", action="store_true", help="list every file that was checked")
    parser.add_argument("--root", default=TEXTURE_ROOT)
    parser.add_argument("--manifest", default=MANIFEST)
    args = parser.parse_args(argv)

    files = texture_files(args.root)
    if args.verbose:
        for path in files:
            print(f"checked  {os.path.relpath(path, ROOT)}")
    problems = check(args.root, args.manifest)
    for problem in problems:
        print(f"texture: {problem}")
    print(f"ground-textures: {'FAILED' if problems else 'OK'} "
          f"({len(files)} file(s), {len(problems)} problem(s))")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
