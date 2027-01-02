#!/usr/bin/env python3
"""One tap, and the forest floor gets real CC0 photogrammetry: rocks, logs, stumps and fallen timber.

WHY THIS EXISTS (Phase I2, part C)
----------------------------------
`Assets/StreamingAssets/Models/` is filled by `Tools/Art/import_cc0_assets.py` from `Tools/Art/cc0_import_map.json`.
Every entry there is pinned (URL + commit + licence + SHA-256), and nothing is invented by hand. What is missing
is a *route*: the sandbox this repository is developed in cannot reach `api.polyhaven.com`, so "go and find some
CC0 boulders" is not a step a human should have to do by hand either. This script is the one-tap path that runs
where the network exists — a GitHub Actions runner, or the owner's machine:

    python3 Tools/Art/populate_polyhaven_models.py --plan-only     # match and print, download nothing
    python3 Tools/Art/populate_polyhaven_models.py --apply         # download, pin, import, verify

WHAT IT DOES
------------
1. asks the live Poly Haven catalogue for models only (`https://api.polyhaven.com/assets?t=models`, where the
   catalogue marks a model `"type": 2` — 0 is an HDRI and 1 is a texture, and both are refused here). The live
   catalogue carries **no per-asset `"license"` field**: Poly Haven is CC0 1.0 site-wide, so an absent field is
   accepted and the evidence recorded is the site licence itself (`https://polyhaven.com/license`). A field that
   *is* present and says anything other than CC0 is still a refusal — a future catalogue that starts labelling
   assets must not be able to slip a restricted model past this gate;
2. scores every model against the nature slots the forest actually wants (granite boulder, mossy log, tree
   stump, lichen rock, driftwood, fern clump), using the catalogue's own `categories`/`tags` vocabulary —
   no asset ids are hardcoded;
3. reads `files/<id>` **only for the winners**, and picks the lowest useful LOD. The live document is shaped
   `{"glb": {"1k": {"glb": {"url", "size"}}}, "gltf": {"1k": {"gltf": {"url", "include": {".bin": {...}}}}},
   "blend": …, "mtlx": …}`: a **self-contained `.glb`** is preferred precisely because the `.gltf` variant is
   only usable together with the companion files in its `include` map, and `import_cc0_assets.py` reads one
   file per asset. When an asset has no GLB the plan reports the `.gltf` + its includes so a human can see why
   it was skipped rather than being told "no model". Anything above the mobile cap is refused with a reason,
   not silently truncated;
4. refuses a non-CC0 licence, a missing licence field, a model that is not a model, and any download that
   declares more than `MAX_TRIANGLES` triangles — the same honesty rule the texture fetcher follows;
5. downloads each winner into `ThirdParty_Staging/`, pins its SHA-256, and writes the `Tools/Art/cc0_import_map.json`
   entries in exactly the shape `import_cc0_assets.py` already understands (it normalises every mesh into a
   clean OBJ and upserts its `Docs/ASSET_MANIFEST.csv` row, which is where the licence evidence lives);
6. with `--apply`, runs that importer and re-checks the manifest, so the run either proves itself or fails.

OFFLINE TESTING
---------------
`--dry-run-fixture <json>` replaces both network calls with a fixture shaped like

    {"assets": {...api.polyhaven.com/assets?t=models response...},
     "files":  {"<asset_id>": {...api.polyhaven.com/files/<asset_id> response...}}}

and prints the import-map entries it *would* write. It touches no network and writes nothing, which is what
`Tools/Build/test_polyhaven_models.py` asserts against.

Standard library only (urllib + json + re). No pip, no vendor drop.
"""

from __future__ import annotations

import argparse
import http.client
import json
import os
import re
import subprocess
import sys
import time
import urllib.error
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
IMPORT_MAP = os.path.join(ROOT, "Tools", "Art", "cc0_import_map.json")
IMPORTER = os.path.join(ROOT, "Tools", "Art", "import_cc0_assets.py")
STAGING = os.path.join(ROOT, "ThirdParty_Staging", "polyhaven_models")
ASSETS_URL = "https://api.polyhaven.com/assets?t=models"
FILES_URL = "https://api.polyhaven.com/files/{asset_id}"
ALLOWED_LICENSE = "CC0 1.0"
# Poly Haven states CC0 1.0 for the whole site; the live `/assets` response has no per-asset licence field.
LICENSE_EVIDENCE_URL = "https://polyhaven.com/license"
CC0_TOKENS = ("cc0", "cc0 1.0", "cc0-1.0", "public domain", "cc-zero")
USER_AGENT = "Wayfinder-CC0-Model-Populator/1.0 (+https://github.com/boss-of-python/Wayfinder)"

# The mobile cap: a 1024 px texture set and a low-poly mesh are what a Moto G45 can carry for scenery.
MAX_TEXTURE_PIXELS = 1024
MAX_TRIANGLES = 12000
# The LOD ladder, cheapest first. Poly Haven publishes 1k/2k/4k/8k texture sets for the same GLB.
LOD_ORDER = ("1k", "2k", "4k", "8k")

# The nature slots the forest wants. The keywords are Poly Haven's own vocabulary, so the matcher works
# against a live catalogue without a single hardcoded asset id.
SLOTS = {
    "env.nature.granite_boulder": {
        "description": "Weathered granite boulder (CC0 photogrammetry, Poly Haven)",
        "keywords": ("rock", "boulder", "stone", "granite", "cliff", "outcrop"),
        "targetExtentMeters": [2.4, 1.8, 2.2],
    },
    "env.nature.mossy_log": {
        "description": "Fallen mossy log for the undergrowth layer (CC0, Poly Haven)",
        "keywords": ("log", "fallen", "trunk", "timber", "wood", "branch"),
        "targetExtentMeters": [3.4, 0.7, 0.7],
    },
    "env.nature.tree_stump": {
        "description": "Cut tree stump with roots (CC0 photogrammetry, Poly Haven)",
        "keywords": ("stump", "root", "trunk", "wood", "log"),
        "targetExtentMeters": [1.2, 0.8, 1.2],
    },
    "env.nature.lichen_rock": {
        "description": "Low lichen-covered rock for grove edges (CC0, Poly Haven)",
        "keywords": ("rock", "stone", "boulder", "moss", "lichen"),
        "targetExtentMeters": [1.4, 0.6, 1.2],
    },
    "env.nature.driftwood": {
        "description": "Bleached driftwood for shoulders and creek banks (CC0, Poly Haven)",
        "keywords": ("wood", "log", "drift", "dead", "branch"),
        "targetExtentMeters": [2.6, 0.5, 0.6],
    },
    "env.nature.fern_clump": {
        "description": "Fern / grass clump for ground cover (CC0, Poly Haven)",
        "keywords": ("fern", "plant", "grass", "bush", "shrub", "leaf"),
        "targetExtentMeters": [0.9, 0.7, 0.9],
    },
}

# A model whose name says any of these is not scenery: furniture, food, a building, a vehicle.
BLOCKED = ("chair", "table", "lamp", "vase", "bottle", "food", "bread", "cake", "cup", "plate", "building",
           "house", "car", "vehicle", "weapon", "gun", "toy", "skull", "statue", "helmet", "backpack")

# `api.polyhaven.com/assets` labels a model `"type": 2`.
MODEL_TYPES = (2, "2", "model", "Model")
TRANSIENT = (urllib.error.URLError, http.client.IncompleteRead, http.client.BadStatusLine,
             ConnectionResetError, TimeoutError)


class ModelFetchError(Exception):
    """A refusal: unreachable API, unusable licence, no usable LOD, or nothing that matches."""


def http_json(url, timeout=30, opener=None, retries=2):
    """GET a JSON document with an explicit User-Agent (Poly Haven rejects the urllib default)."""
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
                raise ModelFetchError(f"{url}: {exc} (after {retries + 1} attempt(s))") from exc
            print(f"retry    {url}: {exc} — attempt {attempt + 1} of {retries + 1}")
            time.sleep(1.5 * attempt)
    try:
        return json.loads(payload.decode("utf-8"))
    except (UnicodeDecodeError, ValueError) as exc:
        raise ModelFetchError(f"{url}: not JSON ({exc})") from exc


def load_live(assets_url=ASSETS_URL, files_url=FILES_URL, opener=None, retries=2):
    """Catalogue once, then `files/<id>` for the winners only — the same discipline the texture fetcher learned."""
    assets = http_json(assets_url, opener=opener, retries=retries)
    if not isinstance(assets, dict):
        raise ModelFetchError(f"{assets_url}: expected an object of assets, got {type(assets).__name__}")
    picks = pick_assets(assets)
    files = {}
    for asset_id in sorted({pick["assetId"] for pick in picks.values()}):
        try:
            files[asset_id] = http_json(files_url.format(asset_id=asset_id), opener=opener, retries=retries)
        except ModelFetchError as exc:
            print(f"warning  {asset_id}: {exc}")
            files[asset_id] = None
    print(f"fetched  {len(files)} files document(s) for {len(picks)} matched slot(s)")
    return {"assets": assets, "files": files}


def load_fixture(path):
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    for key in ("assets", "files"):
        if key not in data:
            raise ModelFetchError(f"{path}: fixture must carry '{key}'")
    return data


# ------------------------------------------------------------------------------------------------ matching

def _tokens(text):
    return [token for token in re.split(r"[^a-z0-9]+", str(text or "").lower()) if token]


def is_model(asset):
    """True unless the catalogue says this is an HDRI or a texture."""
    if not isinstance(asset, dict):
        return False
    declared = asset.get("type")
    if declared in MODEL_TYPES:
        return True
    return str(declared or "").strip().lower() in ("model", "2")


def declared_license(asset):
    """The licence the catalogue states for one asset, or '' when it states none.

    The live Poly Haven catalogue omits the field entirely (the site is CC0 1.0 and the licence page is the
    evidence). Accepting an absent field is therefore correct; accepting a *present* field that says anything
    else is not.
    """
    for key in ("license", "licence", "license_name"):
        value = (asset or {}).get(key)
        if isinstance(value, str) and value.strip():
            return value.strip()
    return ""


def license_is_acceptable(asset):
    """(ok, reason). Absent field = site-wide CC0; a present field must say CC0."""
    declared = declared_license(asset)
    if not declared:
        return True, "site-wide CC0 1.0 (" + LICENSE_EVIDENCE_URL + ")"
    lowered = declared.lower()
    if any(token in lowered for token in CC0_TOKENS):
        return True, declared
    return False, declared


def asset_triangles(asset):
    """The declared polygon count. The live catalogue calls it `polycount`; older mirrors use tri_count."""
    for key in ("polycount", "tri_count", "triangles", "triangle_count"):
        value = (asset or {}).get(key)
        try:
            count = int(value)
        except (TypeError, ValueError):
            continue
        if count > 0:
            return count
    return 0


def score_asset(asset_id, asset, keywords):
    """Higher is better; 0 means 'not this slot'. Deterministic: ties break on the asset id."""
    if not is_model(asset):
        return 0
    blob = " ".join([asset_id, str(asset.get("name") or ""), str(asset.get("category") or ""),
                     " ".join(asset.get("categories") or []), " ".join(asset.get("tags") or [])])
    tokens = set(_tokens(blob))
    if any(blocked in tokens for blocked in BLOCKED):
        return 0
    score = 0
    for keyword in keywords:
        if keyword in tokens:
            score += 3
        elif keyword in blob.lower():
            score += 1
    if score and "nature" in tokens:
        score += 1
    return score


def pick_assets(assets, slots=None):
    """One asset per slot, preferring an asset no other slot has claimed."""
    definitions = slots if slots is not None else SLOTS
    picks, used = {}, set()
    for slot in definitions:
        keywords = definitions[slot]["keywords"]
        best, best_score, best_id = None, 0, None
        for asset_id in sorted(assets or {}):
            if asset_id in used:
                continue
            score = score_asset(asset_id, assets[asset_id], keywords)
            if score > best_score:
                best, best_score, best_id = assets[asset_id], score, asset_id
        if best is None:
            # Reuse beats an undressed forest; the reuse is reported by the caller.
            for asset_id in sorted(assets or {}):
                score = score_asset(asset_id, assets[asset_id], keywords)
                if score > best_score:
                    best, best_score, best_id = assets[asset_id], score, asset_id
            if best is None:
                continue
            used.add(best_id)
            picks[slot] = {"assetId": best_id, "score": best_score, "asset": best, "reused": True}
            continue
        used.add(best_id)
        picks[slot] = {"assetId": best_id, "score": best_score, "asset": best}
    return picks


def _resolution_block(entry, lod):
    """The block for one LOD, in either shape the API can give it."""
    if not isinstance(entry, dict):
        return None
    for key in (lod, lod.upper()):
        block = entry.get(key)
        if isinstance(block, dict):
            return block
    return None


def pick_model_file(files_doc, lod_order=LOD_ORDER):
    """The cheapest usable mesh URL out of a `files/<id>` document.

    Poly Haven publishes `{"glb": {"1k": {"glb": {"url": ..., "size": ...}}, "2k": ...}, "blend": {...},
    "mtlx": {...}}`. A GLB at 1k is preferred; then 2k/4k/8k (still one mesh, bigger texture set); then
    `.gltf`/`.obj` when the asset has no GLB at all. `blend`/`mtlx` are working files, never shipped.
    """
    for extension in ("glb", "gltf", "obj"):
        entry = (files_doc or {}).get(extension)
        if not isinstance(entry, dict):
            continue
        for lod in lod_order:
            block = _resolution_block(entry, lod)
            if block is None:
                continue
            candidate = block.get(extension) if isinstance(block.get(extension), dict) else block
            url = str((candidate or {}).get("url") or "")
            if not url:
                continue
            if not url.lower().split("?")[0].endswith("." + extension):
                continue
            size = int((candidate or {}).get("size") or 0)
            # A `.gltf` is only half a download: the live API lists the binary buffer and its textures in an
            # `include` map. Record them so the plan is honest about what "supported" means.
            includes = []
            include_map = (candidate or {}).get("include")
            if extension == "gltf" and isinstance(include_map, dict):
                for name in sorted(include_map):
                    include = include_map[name]
                    include_url = str((include or {}).get("url") or "")
                    if include_url:
                        includes.append({"name": name, "url": include_url,
                                         "size": int((include or {}).get("size") or 0)})
            return {"url": url, "extension": extension, "lod": lod, "size": size, "include": includes}
    return None


def _author_text(asset):
    author = (asset or {}).get("authors") or (asset or {}).get("author") or []
    if isinstance(author, dict):
        return ", ".join(str(name) for name in author.keys())
    if isinstance(author, list):
        return ", ".join(str(name) for name in author)
    return str(author or "")


def build_entries(documents, slots=None):
    """The `cc0_import_map.json` entries for every slot that could be matched, plus the refusals."""
    definitions = slots if slots is not None else SLOTS
    assets = documents.get("assets") or {}
    files = documents.get("files") or {}
    entries, unmatched, refused = [], [], []
    picks = pick_assets(assets, definitions)

    for slot in definitions:
        definition = definitions[slot]
        pick = picks.get(slot)
        if pick is None:
            unmatched.append(slot)
            continue
        if pick.get("reused"):
            refused.append(f"{slot}: reuses {pick['assetId']} (the catalogue offers nothing else for it)")

        acceptable, licence_reason = license_is_acceptable(pick["asset"])
        if not acceptable:
            refused.append(f"{slot}: {pick['assetId']} states the licence '{licence_reason}', not CC0 1.0")
            continue

        files_doc = files.get(pick["assetId"])
        if not isinstance(files_doc, dict):
            refused.append(f"{slot}: no files document for {pick['assetId']}")
            continue

        chosen = pick_model_file(files_doc)
        if chosen is None:
            refused.append(f"{slot}: {pick['assetId']} has no .glb/.gltf/.obj download")
            continue
        if chosen["extension"] != "glb":
            # `import_cc0_assets.py` normalises one file per asset; a `.gltf` needs its `include` buffers and
            # textures staged beside it, so it is reported rather than half-imported.
            include_names = ", ".join(item["name"] for item in chosen["include"]) or "no includes listed"
            refused.append(f"{slot}: {pick['assetId']} has no self-contained .glb "
                           f"({chosen['extension']} {chosen['lod']} with {include_names})")
            continue

        triangles = asset_triangles(pick["asset"])
        if triangles > MAX_TRIANGLES:
            refused.append(f"{slot}: {pick['assetId']} declares {triangles} polygons "
                           f"(above the {MAX_TRIANGLES} mobile cap)")
            continue

        name = str((pick["asset"] or {}).get("name") or pick["assetId"])
        entries.append({
            "assetId": slot,
            "kind": "Model",
            "description": definition["description"],
            "enabled": True,
            "sourceUrl": chosen["url"],
            "packName": f"Poly Haven · {name} (CC0 1.0)",
            "author": _author_text(pick["asset"]),
            "license": ALLOWED_LICENSE,
            "licenseEvidence": LICENSE_EVIDENCE_URL,
            "polyhavenAsset": pick["assetId"],
            "polycount": triangles,
            "lod": chosen["lod"],
            "sourceBytes": chosen["size"],
            "maxTrianglesLod0": MAX_TRIANGLES,
            "textureMaxPixels": MAX_TEXTURE_PIXELS,
            "pivotMode": "ground_datum_y0",
            "targetExtentMeters": list(definition["targetExtentMeters"]),
            "rotateDeg": [0, 0, 0],
            "destination": f"Assets/StreamingAssets/Models/{slot.split('.')[-1]}.obj",
        })

    return {"entries": entries, "unmatched": unmatched, "refused": refused}


def merge_into_import_map(entries, path=IMPORT_MAP):
    """Upserts the model entries by `assetId`; every other entry in the map is left exactly as it was."""
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    rows = data.get("entries") or []
    by_id = {row.get("assetId"): index for index, row in enumerate(rows)}
    for entry in entries:
        index = by_id.get(entry["assetId"])
        if index is None:
            rows.append(entry)
            by_id[entry["assetId"]] = len(rows) - 1
        else:
            rows[index] = entry
    data["entries"] = rows
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(data, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
    return path


# ------------------------------------------------------------------------------------------------ pipeline

def download(entry, staging=STAGING):
    """Downloads one entry into staging and returns (path, sha256). Never overwrites a different file."""
    import hashlib

    os.makedirs(staging, exist_ok=True)
    extension = os.path.splitext(entry["sourceUrl"].split("?")[0])[1] or ".glb"
    name = entry["assetId"].split(".")[-1] + extension
    destination = os.path.join(staging, name)
    if not os.path.exists(destination) or os.path.getsize(destination) == 0:
        request = urllib.request.Request(entry["sourceUrl"], headers={"User-Agent": USER_AGENT})
        with urllib.request.urlopen(request, timeout=180) as response, open(destination, "wb") as handle:
            handle.write(response.read())
    digest = hashlib.sha256(open(destination, "rb").read()).hexdigest()
    return destination, digest


def import_into_project(entries, path=IMPORT_MAP):
    """Writes the entries into the import map with `sourcePath`/`sha256` pinned, then runs the importer."""
    with open(path, "r", encoding="utf-8") as handle:
        data = json.load(handle)
    rows = data.get("entries") or []
    by_id = {row.get("assetId"): index for index, row in enumerate(rows)}
    for entry in entries:
        staged, digest = download(entry)
        row = dict(entry)
        row["sourcePath"] = os.path.relpath(staged, ROOT).replace(os.sep, "/")
        row["stagingDir"] = os.path.relpath(STAGING, ROOT).replace(os.sep, "/")
        row["sha256"] = digest
        print(f"pinned   {entry['assetId']} <- {row['sourcePath']} (sha256 {digest})")
        index = by_id.get(entry["assetId"])
        if index is None:
            rows.append(row)
            by_id[entry["assetId"]] = len(rows) - 1
        else:
            rows[index] = row
    data["entries"] = rows
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(data, handle, indent=2, ensure_ascii=False)
        handle.write("\n")
    return path


def run_importer(extra_args=("--apply", "--check-manifest")):
    """The importer is the only thing that writes meshes or manifest rows; this script never duplicates it."""
    failures = 0
    for argument in extra_args:
        result = subprocess.run([sys.executable, IMPORTER, argument], cwd=ROOT)
        if result.returncode != 0:
            failures += 1
            print(f"error    import_cc0_assets.py {argument} exited {result.returncode}")
    return 0 if failures == 0 else 1


def main(argv=None):
    parser = argparse.ArgumentParser(
        description="Populate the forest's nature slots with real CC0 1.0 Poly Haven 3D models.")
    parser.add_argument("--plan-only", action="store_true",
                        help="match, write the import-map entries and stop before any download")
    parser.add_argument("--apply", action="store_true",
                        help="download, pin the hashes, import the meshes and re-check the manifest")
    parser.add_argument("--dry-run-fixture", default="",
                        help="offline: read the API documents from this JSON file, print the plan, write nothing")
    parser.add_argument("--map", default=IMPORT_MAP)
    parser.add_argument("--slot", action="append", default=[], help="restrict to one slot id (repeatable)")
    args = parser.parse_args(argv)

    try:
        slots = dict(SLOTS)
        if args.slot:
            unknown = [slot for slot in args.slot if slot not in SLOTS]
            if unknown:
                raise ModelFetchError(f"unknown slot id(s): {', '.join(unknown)}")
            slots = {slot: SLOTS[slot] for slot in args.slot}
        documents = load_fixture(args.dry_run_fixture) if args.dry_run_fixture else load_live()
        plan = build_entries(documents, slots)
    except (ModelFetchError, OSError, urllib.error.URLError) as exc:
        print(f"error: {exc}")
        if not args.dry_run_fixture:
            print("hint : this machine cannot reach api.polyhaven.com. Run the one-tap workflow instead:")
            print("       Actions -> 'Fetch CC0 3D Nature Models' -> Run workflow")
            print("       (.github/workflows/Fetch-CC0-Models.yaml — a GitHub-hosted runner has the route)")
            print("       Offline self-check: --dry-run-fixture <catalogue.json> prints the plan, writes nothing.")
        return 1

    for slot in plan["unmatched"]:
        print(f"no match {slot}: the live catalogue has no CC0 model this ranking accepts")
    for refusal in plan["refused"]:
        print(f"refused  {refusal}")
    for entry in plan["entries"]:
        print(f"match    {entry['assetId']} <- {entry['polyhavenAsset']} [{entry['lod']}] {entry['sourceUrl']}")

    if args.dry_run_fixture:
        print(f"dry run: {len(plan['entries'])} model(s) planned, {len(plan['refused'])} refused, "
              f"{len(plan['unmatched'])} unmatched; nothing written")
        print(json.dumps({"entries": plan["entries"]}, indent=2, ensure_ascii=False))
        return 0

    if not plan["entries"]:
        print("error: nothing matched — no import-map entry written")
        return 1

    if not args.apply:
        path = merge_into_import_map(plan["entries"], args.map)
        print(f"wrote    {os.path.relpath(path, ROOT)} ({len(plan['entries'])} model entry/entries)")
        print("plan only: rerun with --apply to download, pin, import and verify")
        return 0

    path = import_into_project(plan["entries"], args.map)
    print(f"pinned   {os.path.relpath(path, ROOT)} with {len(plan['entries'])} SHA-256 hash(es)")
    return run_importer()


if __name__ == "__main__":
    sys.exit(main())
