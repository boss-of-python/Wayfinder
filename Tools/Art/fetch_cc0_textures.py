#!/usr/bin/env python3
"""Fetch a pinned CC0 ground-texture set and install it (Phase G2, owner-machine helper).

This sandbox has no route to ambientCG or Poly Haven, so nothing is downloaded here. This tool exists so
the owner can run one command on a machine with internet, and so the licence rules are enforced by code
rather than by memory:

* the source list is declared in ``Tools/Art/cc0_texture_sources.json`` — the tool never invents a URL;
* a license that is not exactly ``CC0 1.0`` is refused before any byte is written (LEGAL-01);
* a file whose SHA-256 does not match the recorded one is refused, and the tool will not pin a hash on its
  own unless you pass ``--accept-new`` (which prints what it pinned so you can commit it knowingly);
* nothing is written into ``Assets/`` unless ``--apply`` is given, and ``--apply`` re-hashes what it copies.

Usage::

    python3 Tools/Art/fetch_cc0_textures.py --list
    python3 Tools/Art/fetch_cc0_textures.py --fetch --accept-new      # download + pin the hashes
    python3 Tools/Art/fetch_cc0_textures.py --fetch                   # download, verify against pinned
    python3 Tools/Art/fetch_cc0_textures.py --apply                   # copy verified files + manifest rows

Standard library only (urllib), like the importer: CI runs it with no downloads and only `--list`.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import json
import os
import shutil
import sys
import urllib.parse
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SOURCES = os.path.join(ROOT, "Tools", "Art", "cc0_texture_sources.json")
STAGING = os.path.join(ROOT, "ThirdParty_Staging", "textures")
DESTINATION = os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Textures", "Ground")
MANIFEST = os.path.join(ROOT, "Docs", "ASSET_MANIFEST.csv")
MANIFEST_HEADER = ["asset_id", "kind", "description", "source", "license", "provenance", "status", "notes"]
ALLOWED_LICENSE = "CC0 1.0"
ALLOWED_EXTENSIONS = (".png", ".jpg", ".jpeg", ".tga")
REQUIRED_FIELDS = ("slot", "url", "packName", "license")


class FetchError_(Exception):
    """A refusal: bad licence, unpinned hash, wrong extension, or a hash mismatch."""


def sha256_of(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(65536), b""):
            digest.update(chunk)
    return digest.hexdigest()


def load_sources(path=SOURCES):
    if not os.path.exists(path):
        raise FetchError_(f"source list not found: {os.path.relpath(path, ROOT)}")
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    entries = data.get("entries", []) if isinstance(data, dict) else data
    if not isinstance(entries, list):
        raise FetchError_("'entries' must be a list")
    return [entry for entry in entries if isinstance(entry, dict) and entry.get("enabled", True)]


def validate(entry):
    """Rejects everything that could put a non-CC0 file in the repository."""
    for field in REQUIRED_FIELDS:
        if not str(entry.get(field) or "").strip():
            raise FetchError_(f"{entry.get('slot') or '(entry)'}: missing '{field}'")
    if entry["license"].strip() != ALLOWED_LICENSE:
        raise FetchError_(
            f"{entry['slot']}: license '{entry['license']}' refused — only '{ALLOWED_LICENSE}' may ship (LEGAL-01)")
    url = entry["url"].strip()
    if not url.startswith(("http://", "https://", "file://")):
        raise FetchError_(f"{entry['slot']}: url must be absolute (http(s) or file for tests)")
    suffix = os.path.splitext(urllib.parse.urlparse(url).path)[1].lower()
    if suffix not in ALLOWED_EXTENSIONS:
        raise FetchError_(f"{entry['slot']}: url must point at one of {', '.join(ALLOWED_EXTENSIONS)}")
    pinned = str(entry.get("sha256") or "").strip().lower()
    if pinned and (len(pinned) != 64 or any(c not in "0123456789abcdef" for c in pinned)):
        raise FetchError_(f"{entry['slot']}: recorded sha256 is not a 64-character hex digest")
    return entry


def staged_path(entry, staging=STAGING):
    suffix = os.path.splitext(urllib.parse.urlparse(entry["url"]).path)[1].lower()
    return os.path.join(staging, entry["slot"] + suffix)


def fetch(entry, staging=STAGING, accept_new=False, opener=None):
    """Downloads one entry and returns the staged path. Verifies the pinned hash when there is one."""
    entry = validate(entry)
    target = staged_path(entry, staging)
    os.makedirs(os.path.dirname(target), exist_ok=True)
    opener = opener or urllib.request.urlopen
    with opener(entry["url"], timeout=60) as response, open(target, "wb") as handle:
        shutil.copyfileobj(response, handle)

    actual = sha256_of(target)
    pinned = str(entry.get("sha256") or "").strip().lower()
    if pinned and actual != pinned:
        os.remove(target)
        raise FetchError_(f"{entry['slot']}: sha256 {actual[:12]}… does not match the pinned {pinned[:12]}… — refused")
    if not pinned and not accept_new:
        os.remove(target)
        raise FetchError_(f"{entry['slot']}: no sha256 pinned yet; rerun with --accept-new to pin {actual}")
    return target, actual


def install(slot, staged, source_entry, destination=DESTINATION, manifest=MANIFEST):
    """Copies a verified file into Resources and upserts its manifest row."""
    os.makedirs(destination, exist_ok=True)
    target = os.path.join(destination, os.path.basename(staged))
    shutil.copyfile(staged, target)
    digest = sha256_of(target)

    rows, header = [], list(MANIFEST_HEADER)
    if os.path.exists(manifest):
        with open(manifest, "r", encoding="utf-8", newline="") as handle:
            reader = csv.DictReader(handle)
            header = reader.fieldnames or list(MANIFEST_HEADER)
            rows = [dict(row) for row in reader]

    asset_id = "tex." + slot
    row = next((existing for existing in rows if existing.get("asset_id") == asset_id), None)
    if row is None:
        row = {"asset_id": asset_id}
        rows.append(row)
    row.update({
        "asset_id": asset_id,
        "kind": "Texture",
        "description": f"{slot} (1K CC0 ground map)",
        "source": source_entry["url"],
        "license": ALLOWED_LICENSE,
        "provenance": f"{source_entry.get('packName', 'CC0 pack')}"
                      f"{' / ' + source_entry.get('author', '') if source_entry.get('author') else ''}"
                      f" · sha256 {digest}",
        "status": "Imported",
        "notes": f"Resources/Textures/Ground/{os.path.basename(target)}",
    })
    with open(manifest, "w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=header, lineterminator="\n")
        writer.writeheader()
        for existing in rows:
            writer.writerow({key: existing.get(key, "") for key in header})
    return target, digest


def verify(slot, entry, destination=DESTINATION, manifest=MANIFEST):
    """Re-checks an installed file against the manifest row. Returns a list of problems."""
    problems = []
    target = os.path.join(destination, os.path.basename(staged_path(entry)))
    if not os.path.exists(target):
        return [f"{slot}: not installed at {os.path.relpath(target, ROOT)}"]
    digest = sha256_of(target)
    pinned = str(entry.get("sha256") or "").strip().lower()
    if pinned and digest != pinned:
        problems.append(f"{slot}: sha256 on disk {digest[:12]}… != pinned {pinned[:12]}…")
    rows, _ = [], None
    if os.path.exists(manifest):
        with open(manifest, "r", encoding="utf-8", newline="") as handle:
            rows = list(csv.DictReader(handle))
    row = next((existing for existing in rows if existing.get("asset_id") == "tex." + slot), None)
    if row is None:
        problems.append(f"{slot}: no 'tex.{slot}' row in the manifest")
        return problems
    if (row.get("license") or "").strip() != ALLOWED_LICENSE:
        problems.append(f"{slot}: manifest license is not '{ALLOWED_LICENSE}'")
    if digest not in (row.get("provenance") or ""):
        problems.append(f"{slot}: manifest provenance does not record the hash on disk")
    return problems


def main(argv=None):
    parser = argparse.ArgumentParser(description="Fetch pinned CC0 ground textures (owner-machine helper).")
    parser.add_argument("--list", action="store_true", help="print the declared sources")
    parser.add_argument("--fetch", action="store_true", help="download into ThirdParty_Staging/textures")
    parser.add_argument("--apply", action="store_true", help="copy verified files into Resources + manifest")
    parser.add_argument("--accept-new", action="store_true", help="pin a hash for an entry that has none")
    parser.add_argument("--verify", action="store_true", help="re-check installed files against the manifest")
    parser.add_argument("--sources", default=SOURCES)
    args = parser.parse_args(argv)

    try:
        entries = load_sources(args.sources)
    except FetchError_ as exc:
        print(f"error: {exc}")
        return 1

    if args.verify:
        problems = []
        for entry in entries:
            try:
                problems.extend(verify(entry["slot"], validate(entry)))
            except FetchError_ as exc:
                problems.append(str(exc))
        for problem in problems:
            print(f"problem: {problem}")
        print(f"verify: {'FAILED' if problems else 'OK'} ({len(entries)} declared, {len(problems)} problem(s))")
        return 1 if problems else 0

    if args.list or not (args.fetch or args.apply):
        for entry in entries:
            pinned = (entry.get("sha256") or "").strip()
            print(f"{entry.get('slot')}: {entry.get('license')} · {entry.get('packName')} · "
                  f"{'pinned' if pinned else 'UNPINNED'} · {entry.get('url')}")
        print(f"{len(entries)} declared source(s); nothing downloaded.")
        return 0

    failures = 0
    for entry in entries:
        try:
            entry = validate(entry)
            if args.fetch:
                staged, digest = fetch(entry, accept_new=args.accept_new)
                print(f"fetched  {entry['slot']} -> {os.path.relpath(staged, ROOT)} (sha256 {digest})")
            else:
                staged = staged_path(entry)
                if not os.path.exists(staged):
                    raise FetchError_(f"{entry['slot']}: not staged yet — run --fetch first")
                if entry.get("sha256") and sha256_of(staged) != entry["sha256"].strip().lower():
                    raise FetchError_(f"{entry['slot']}: staged file does not match the pinned sha256")
                installed, digest = install(entry["slot"], staged, entry)
                print(f"installed {entry['slot']} -> {os.path.relpath(installed, ROOT)} (sha256 {digest})")
        except FetchError_ as exc:
            failures += 1
            print(f"error    {exc}")

    print(f"{len(entries) - failures}/{len(entries)} source(s) handled, {failures} error(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
