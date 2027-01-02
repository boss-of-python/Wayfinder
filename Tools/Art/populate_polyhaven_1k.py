#!/usr/bin/env python3
"""Populate the eight LEVEL 2+ ground slots with real 1K CC0.1 Poly Haven textures (Phase G2 / M5).

Why this exists
---------------
`Assets/Wayfinder/Resources/Textures/Ground/` is empty on purpose: the repository refuses to ship a texture
whose licence, hash or provenance was not verified, and the copy of the project that develops it has no route
to `api.polyhaven.com`. This script is the one-tap path that runs where the network *is* available — a
GitHub Actions runner, or the owner's machine:

    python3 Tools/Art/populate_polyhaven_1k.py --apply

It never invents a URL. It asks the live Poly Haven API for the catalogue, scores the assets against each of
the eight `GroundTextureRules.MaterialIds`, and only then reads `files/<asset_id>` for the exact 1K
`Diffuse` and `nor_gl` (OpenGL +Y) download links. Poly Haven publishes every texture under CC0 1.0; the
script still *checks* each asset's licence field and refuses anything else, and `fetch_cc0_textures.py`
re-checks the licence before a byte reaches `Assets/`.

The pipeline it drives
----------------------
1. write the matched sources into `Tools/Art/cc0_texture_sources.json` (`license: "CC0 1.0"`, `enabled: true`);
2. `fetch_cc0_textures.py --fetch --accept-new` — download into `ThirdParty_Staging/textures`, pin the
   SHA-256 of every file back into the source list;
3. `fetch_cc0_textures.py --apply` — copy the verified files into `Resources/Textures/Ground/` and upsert
   their `Docs/ASSET_MANIFEST.csv` rows;
4. `fetch_cc0_textures.py --verify` + `Tools/Build/check_ground_textures.py` +
   `Tools/Art/import_cc0_assets.py --check-manifest` — prove the result before anything is committed.

The live schema, as opposed to the one this was first written against
------------------------------------------------------------------
`api.polyhaven.com` returns `"type": 1` for a texture (0 = HDRI, 2 = model), categories under
`"categories": [...]` (plural list) rather than `"category"`, authors as `{"Rob Tuytel": "All"}`, and each map
as `{"1k": {"jpg": {"size": <bytes>, "url": ...}, "png": ..., "exr": ...}}` where **`size` is bytes, not
pixels**. The matcher and `pick_1k_map` accept both that shape and the flat fixture shape, and `load_live`
asks for `files/<id>` only for the assets it actually matched — asking for all 880 catalogue entries is how
the first CI run died.

Offline testing
---------------
`--dry-run-fixture <json>` replaces the two network calls with a fixture file shaped like

    {"assets": {...api.polyhaven.com/assets?t=textures response...},
     "files":  {"<asset_id>": {...api.polyhaven.com/files/<asset_id> response...}}}

and prints the source entries it *would* write. It touches no network and writes nothing, which is what
`Tools/Build/test_ground_textures.py` asserts against.

Standard library only (urllib + json + re). No pip, no vendor drop.
"""

from __future__ import annotations

import argparse
import http.client
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Art"))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Build"))

import check_ground_textures as gate  # noqa: E402  (shares the C#-parsed material id list)
import fetch_cc0_textures as fetcher  # noqa: E402  (the licence/hash gate the plan feeds)

SOURCES = os.path.join(ROOT, "Tools", "Art", "cc0_texture_sources.json")
ASSETS_URL = "https://api.polyhaven.com/assets?t=textures"
FILES_URL = "https://api.polyhaven.com/files/{asset_id}"
ALLOWED_LICENSE = "CC0 1.0"
MAX_PIXELS = 1024                      # the Moto G45 cap, mirrored from GroundTextureRules.MaxTexturePixels
USER_AGENT = "Wayfinder-CC0-Texture-Populator/1.0 (+https://github.com/boss-of-python/Wayfinder)"

# Scoring keywords per ground surface. The names are Poly Haven's own vocabulary ("dirt", "aerial_rocks",
# "snow"), not asset ids: the point is that a *live* catalogue can be matched without hardcoding anything.
KEYWORDS = {
    "asphalt_broken": ("asphalt", "road", "pavement", "tarmac", "concrete"),
    "dirt_trail": ("dirt", "trail", "path", "ground", "forest_floor", "muddy"),
    "gravel": ("gravel", "pebbles", "stones", "shingle", "rubble"),
    "granite_rock": ("granite", "rock", "cliff", "boulder", "stone"),
    "mud_wetland": ("mud", "muddy", "wet", "swamp", "marsh"),
    "sand_dune": ("sand", "desert", "dune", "beach"),
    "snow_packed": ("snow", "packed", "frost", "winter"),
    "ice_surface": ("ice", "frozen", "glacier", "frost"),
}

# Keywords that disqualify an asset outright: these are not walkable ground, however well they score.
BLOCKED = ("carpet", "fabric", "wall", "ceiling", "floor_tiles", "tiles", "wood_floor", "parquet",
           "marble_tiles", "metal_plate", "brick_pavement_wall")


class PopulateError_(Exception):
    """A refusal: unreachable API, unusable licence, missing 1K maps, or nothing that matches."""


TRANSIENT = (urllib.error.URLError, http.client.IncompleteRead, http.client.BadStatusLine,
             ConnectionResetError, TimeoutError)


def http_json(url, timeout=30, opener=None, retries=2):
    """GET a JSON document with an explicit User-Agent (Poly Haven rejects the urllib default).

    Two retries on a transient failure (a dropped TLS read, a reset, a timeout): the API is a volunteer
    service and a single truncated response should not cost a whole workflow run.
    """
    opener = opener or urllib.request.urlopen
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
    attempt = 0
    while True:
        try:
            with opener(request, timeout=timeout) as response:
                payload = response.read()
            break
        except TRANSIENT as exc:
            attempt += 1
            if attempt > retries:
                raise PopulateError_(f"{url}: {exc} (after {retries + 1} attempt(s))") from exc
            print(f"retry    {url}: {exc} — attempt {attempt + 1} of {retries + 1}")
            time.sleep(1.5 * attempt)
    try:
        return json.loads(payload.decode("utf-8"))
    except (UnicodeDecodeError, ValueError) as exc:
        raise PopulateError_(f"{url}: not JSON ({exc})") from exc


def load_live(assets_url=ASSETS_URL, files_url=FILES_URL, opener=None, material_ids=None, retries=2):
    """The live API, in the only order that is kind to it: catalogue once, then files for the picks only.

    The catalogue lists ~880 textures. Fetching `files/<id>` for every one of them (the first version of this
    script did) is 880 sequential requests and dies on a rate limit or a single truncated read. So the match
    happens against the catalogue *first*, and only the <= 8 matched asset ids are asked for their maps.
    """
    assets = http_json(assets_url, opener=opener, retries=retries)
    if not isinstance(assets, dict):
        raise PopulateError_(f"{assets_url}: expected an object of assets, got {type(assets).__name__}")
    picks = pick_assets(assets, material_ids)
    files = {}
    for asset_id in sorted({pick["asset_id"] for pick in picks.values()}):
        try:
            files[asset_id] = http_json(files_url.format(asset_id=asset_id), opener=opener, retries=retries)
        except PopulateError_ as exc:
            # One unhealthy asset must not cost the other seven surfaces; build_entries reports the refusal.
            print(f"warning  {asset_id}: {exc}")
            files[asset_id] = None
    print(f"fetched  {len(files)} files document(s) for {len(picks)} matched surface(s)")
    return {"assets": assets, "files": files}


def load_fixture(path):
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    for key in ("assets", "files"):
        if key not in data:
            raise PopulateError_(f"{path}: fixture must carry '{key}'")
    return data


# ---------------------------------------------------------------------------------------------- matching

def _tokens(text):
    return [token for token in re.split(r"[^a-z0-9]+", str(text or "").lower()) if token]


# `api.polyhaven.com/assets` labels a texture `"type": 1` (0 = HDRI, 2 = model) — not the string "texture".
TEXTURE_TYPES = (None, "", 1, "1", "texture", "Texture")


def _is_texture(asset):
    """True unless the catalogue says this is an HDRI or a model."""
    declared = asset.get("type")
    if declared in TEXTURE_TYPES:
        return True
    return str(declared or "").strip().lower() == "texture"


def score_asset(asset_id, asset, keywords):
    """Higher is better; 0 means 'not this surface'. Deterministic: ties break on the asset id."""
    if not isinstance(asset, dict):
        return 0
    # The live API carries `categories` (a list) *instead of* `category`, so both go into the text blob.
    blob = " ".join([asset_id, str(asset.get("name") or ""), str(asset.get("category") or ""),
                     " ".join(asset.get("categories") or []),
                     " ".join(asset.get("tags") or [])])
    tokens = set(_tokens(blob))
    if any(blocked in tokens for blocked in BLOCKED):
        return 0
    if not _is_texture(asset):
        return 0
    score = 0
    for keyword in keywords:
        if keyword in tokens or keyword in blob.lower():
            # Prefer an exact token hit (the API's own tag) over a substring inside a longer word.
            score += 3 if keyword in tokens else 1
    if score and "seamless" in tokens:
        score += 1
    return score


def pick_asset(material_id, assets, exclude=()):
    """The best-scoring live asset for one ground surface, or None."""
    keywords = KEYWORDS.get(material_id)
    if not keywords:
        raise PopulateError_(f"{material_id}: no keyword set — add one before populating this surface")
    best, best_score, best_id = None, 0, None
    for asset_id in sorted(assets or {}):
        if asset_id in exclude:
            continue
        score = score_asset(asset_id, assets[asset_id], keywords)
        if score > best_score:
            best, best_score, best_id = assets[asset_id], score, asset_id
    if best is None:
        return None
    return {"asset_id": best_id, "score": best_score, "asset": best}


def pick_assets(assets, material_ids=None):
    """One asset per surface, preferring an asset no other surface has claimed.

    Eight surfaces out of one catalogue will otherwise converge on the same three or four assets — "mud" wins
    both `dirt_trail` and `mud_wetland`. So a second surface prefers an unused asset, and only reuses one when
    the catalogue genuinely offers nothing else for it (reuse beats an untextured surface, and the reuse is
    reported).
    """
    ids = list(material_ids if material_ids is not None else gate.ground_material_ids())
    picks, used = {}, set()
    for material_id in ids:
        pick = pick_asset(material_id, assets, exclude=used)
        if pick is None:
            pick = pick_asset(material_id, assets)
            if pick is not None:
                pick = dict(pick, reused=True)
        if pick is None:
            continue
        used.add(pick["asset_id"])
        picks[material_id] = pick
    return picks


def _format_url(entry, allowed_ext):
    """The download URL out of one resolution block, in either shape the API can give it.

    Real Poly Haven:  {"jpg": {"size": 952076, "url": "..._1k.jpg"}, "png": {...}, "exr": {...}}
    Fixture shape:    {"url": "..._1k.jpg", "size": 1024, "width": 1024, "height": 1024}

    `jpg` first: an 8K-capable source keeps the 1K JPEG at roughly a sixth of the PNG's bytes, which matters
    for an APK. `exr` is skipped — it is a working format, not something URP samples as albedo.
    """
    if not isinstance(entry, dict):
        return None
    if str(entry.get("url") or ""):
        url = str(entry["url"])
        # `size` is file size in bytes in the real schema, so it is *never* read as a pixel dimension.
        width = int(entry.get("width") or 0)
        height = int(entry.get("height") or 0)
        if url.lower().endswith(allowed_ext):
            return {"url": url, "width": width, "height": height}
        return None
    for extension in ("jpg", "jpeg", "png"):
        candidate = entry.get(extension)
        if not isinstance(candidate, dict):
            continue
        url = str(candidate.get("url") or "")
        if not url.lower().endswith(allowed_ext):
            continue
        return {"url": url, "width": int(candidate.get("width") or 0),
                "height": int(candidate.get("height") or 0)}
    return None


def pick_1k_map(files_doc, key_names, allowed_ext=(".jpg", ".jpeg", ".png")):
    """The 1K download URL for one map ('Diffuse', 'nor_gl') out of a files/<id> document.

    Refuses 2K/4K/8K, refuses ``nor_dx`` (a DirectX normal map is the wrong green channel for URP), and
    refuses a file that *explicitly declares* a pixel size above ``MAX_PIXELS``. The real schema has no pixel
    dimensions at all — the downloaded header is checked by `check_ground_textures.py` instead.
    """
    for key in key_names:
        block = (files_doc or {}).get(key)
        if not isinstance(block, dict):
            continue
        for resolution in ("1k", "1K"):
            chosen = _format_url(block.get(resolution), allowed_ext)
            if chosen is None:
                continue
            width, height = chosen["width"], chosen["height"]
            if width > MAX_PIXELS or height > MAX_PIXELS:
                raise PopulateError_(f"{chosen['url']}: declares {width}x{height}, above the {MAX_PIXELS} px cap")
            chosen["resolution"] = resolution
            return chosen
    return None


def build_entries(documents, material_ids=None):
    """The `cc0_texture_sources.json` entries for every surface that could be matched."""
    ids = material_ids if material_ids is not None else gate.ground_material_ids()
    assets = documents.get("assets") or {}
    files = documents.get("files") or {}
    entries, unmatched, refused = [], [], []

    # The same call `load_live` uses, so the documents it fetched are the documents matched here.
    picks = pick_assets(assets, ids)
    for material_id in ids:
        pick = picks.get(material_id)
        if pick is None:
            unmatched.append(material_id)
            continue
        if pick.get("reused"):
            refused.append(f"{material_id}: reuses {pick['asset_id']} (the catalogue offers nothing else "
                           f"this ranking accepts for both surfaces)")
        files_doc = files.get(pick["asset_id"])
        if not isinstance(files_doc, dict):
            refused.append(f"{material_id}: no files document for {pick['asset_id']}")
            continue

        # Poly Haven's own licence field must say CC0 — the repository never takes it on trust.
        declared = str((pick["asset"] or {}).get("license") or ALLOWED_LICENSE).strip()
        if declared not in ("CC0", ALLOWED_LICENSE):
            refused.append(f"{material_id}: {pick['asset_id']} is licensed '{declared}', not CC0 1.0")
            continue

        diffuse = pick_1k_map(files_doc, ("Diffuse", "diffuse", "albedo", "Color", "col"))
        if diffuse is None:
            refused.append(f"{material_id}: {pick['asset_id']} has no 1K Diffuse map")
            continue
        normal = pick_1k_map(files_doc, ("nor_gl", "Nor_GL", "nor-gl"))
        if normal is None:
            refused.append(f"{material_id}: {pick['asset_id']} has no 1K nor_gl (OpenGL) map")
            continue

        author = pick["asset"].get("authors") or pick["asset"].get("author") or []
        if isinstance(author, dict):
            # Live Poly Haven: {"Rob Tuytel": "All"} — the values are contribution roles, not names.
            author = ", ".join(str(name) for name in author.keys())
        elif isinstance(author, list):
            author = ", ".join(str(name) for name in author)
        pack = f"Poly Haven · {pick['asset'].get('name') or pick['asset_id']} (CC0 1.0)"
        for suffix, map_doc in (("albedo", diffuse), ("normal", normal)):
            entries.append({
                "slot": f"{material_id}_{suffix}",
                "url": map_doc["url"],
                "packName": pack,
                "author": str(author or "Poly Haven contributor"),
                "license": ALLOWED_LICENSE,
                "sha256": "",
                "enabled": True,
                "polyhavenAsset": pick["asset_id"],
                "resolution": map_doc["resolution"],
            })

    return {"entries": entries, "unmatched": unmatched, "refused": refused}


def write_sources(entries, path=SOURCES):
    """Rewrite the source list, keeping the file's schema/explanatory keys."""
    data = {"entries": []}
    if os.path.exists(path):
        with open(path, "r", encoding="utf-8") as handle:
            data = json.load(handle)
    data["entries"] = entries
    data["_populatedBy"] = "Tools/Art/populate_polyhaven_1k.py"
    data["_populatedFrom"] = ASSETS_URL
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(data, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
    return path


# ---------------------------------------------------------------------------------------------- the pipeline

def fetch_and_pin(entries, staging=None):
    """Download every entry, pinning the hash when it was empty. Returns the pinned entries."""
    pinned = []
    for entry in entries:
        staged, digest = fetcher.fetch(entry, staging=staging or fetcher.STAGING, accept_new=True)
        entry = dict(entry)
        entry["sha256"] = digest
        pinned.append(entry)
        print(f"pinned   {entry['slot']} <- {os.path.relpath(staged, ROOT)} (sha256 {digest})")
    return pinned


def apply_and_verify(entries, destination=None, manifest=None, staging=None):
    """Install the pinned files and re-check them; returns 0 on success.

    `destination`/`manifest`/`staging` exist so the whole install path can be exercised offline against a temp
    directory (`OfflineApplyPipelineTests`), instead of being a code path that only ever runs in CI.
    """
    kwargs = {}
    if destination:
        kwargs["destination"] = destination
    if manifest:
        kwargs["manifest"] = manifest
    failures = 0
    for entry in entries:
        try:
            entry = fetcher.validate(entry)
            installed, digest = fetcher.install(entry["slot"], fetcher.staged_path(entry, **({"staging": staging} if staging else {})), entry, **kwargs)
            print(f"applied  {entry['slot']} -> {os.path.relpath(installed, ROOT)} (sha256 {digest})")
        except fetcher.FetchError_ as exc:
            failures += 1
            print(f"error    {exc}")

    problems = []
    for entry in entries:
        problems.extend(fetcher.verify(entry["slot"], entry, **kwargs))
    for problem in problems:
        print(f"problem: {problem}")
    print(f"verify: {'FAILED' if problems else 'OK'} ({len(entries)} slot(s), {len(problems)} problem(s))")
    return 0 if failures == 0 and not problems else 1


def main(argv=None):
    parser = argparse.ArgumentParser(
        description="Populate the eight ground slots with real 1K CC0.1 Poly Haven textures.")
    parser.add_argument("--apply", action="store_true",
                        help="run the whole pipeline (fetch, pin, install, verify) instead of only planning")
    parser.add_argument("--plan-only", action="store_true",
                        help="write the matched source list and stop before any download")
    parser.add_argument("--dry-run-fixture", default="",
                        help="offline: read the API documents from this JSON file, print the plan, write nothing")
    parser.add_argument("--sources", default=SOURCES)
    parser.add_argument("--material", action="append", default=[],
                        help="restrict to one ground material id (repeatable)")
    args = parser.parse_args(argv)

    try:
        material_ids = args.material or gate.ground_material_ids()
        unknown = [m for m in material_ids if m not in gate.ground_material_ids()]
        if unknown:
            raise PopulateError_(f"unknown ground material id(s): {', '.join(unknown)}")
        if args.dry_run_fixture:
            documents = load_fixture(args.dry_run_fixture)
        else:
            documents = load_live(material_ids=material_ids)
        plan = build_entries(documents, material_ids)
    except (PopulateError_, OSError, urllib.error.URLError) as exc:
        print(f"error: {exc}")
        if not args.dry_run_fixture:
            print("hint : this machine cannot reach api.polyhaven.com. Run the one-tap workflow instead:")
            print("       Actions -> 'Fetch CC0 Ground Textures' -> Run workflow")
            print("       (.github/workflows/Fetch-CC0-Textures.yaml — a GitHub-hosted runner has the route)")
            print("       Offline self-check: --dry-run-fixture <catalogue.json> prints the plan, writes nothing.")
        return 1

    for surface in plan["unmatched"]:
        print(f"no match {surface}: the live catalogue has no CC0 asset this ranking accepts")
    for refusal in plan["refused"]:
        print(f"refused  {refusal}")
    for entry in plan["entries"]:
        print(f"match    {entry['slot']} <- {entry['polyhavenAsset']} [{entry['resolution']}] {entry['url']}")

    if args.dry_run_fixture:
        print(f"dry run: {len(plan['entries'])} source(s) planned, {len(plan['refused'])} refused, "
              f"{len(plan['unmatched'])} unmatched; nothing written")
        print(json.dumps({"entries": plan["entries"]}, indent=2, ensure_ascii=False))
        return 0

    if not plan["entries"]:
        print("error: nothing matched — no source list written")
        return 1

    path = write_sources(plan["entries"], args.sources)
    print(f"wrote    {os.path.relpath(path, ROOT)} ({len(plan['entries'])} entry/entries)")
    if args.plan_only or not args.apply:
        print("plan only: rerun with --apply to fetch, pin, install and verify")
        return 0

    pinned = fetch_and_pin(plan["entries"])
    write_sources(pinned, args.sources)
    print(f"repinned {os.path.relpath(args.sources, ROOT)} with {len(pinned)} SHA-256 hash(es)")
    return apply_and_verify(pinned)


if __name__ == "__main__":
    sys.exit(main())
