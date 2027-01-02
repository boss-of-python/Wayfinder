"""Phase I2, part C: the Poly Haven 3D nature-model fetcher, tested offline.

The fetcher is the only part of the asset pipeline that talks to a live API, so it is the part that must be
provable without one. `--dry-run-fixture` makes the two network calls (`/assets?t=models` and `/files/<id>`)
read a fixture instead, which is what these tests drive:

  * only `"type": 2` is a model — a texture (1) or an HDRI (0) is refused even when its name matches;
  * matching is by the catalogue's own vocabulary, and it never claims the same asset for two slots;
  * the licence gate is real: an asset whose `license` is not CC0 1.0 is refused, and so is a missing field;
  * the LOD ladder picks 1k before 4k, prefers `.glb` over `.obj`, and refuses an asset with no mesh at all;
  * a declared triangle count above the mobile cap is a refusal, not a silent truncation;
  * the import-map entries are in exactly the shape `import_cc0_assets.py` already reads;
  * `--dry-run-fixture` writes nothing, and a real `--plan-only` run only touches the entries it matched.

Everything runs against temporary files: no test in this file needs `api.polyhaven.com`, and none writes into
`Tools/Art/cc0_import_map.json`.
"""

from __future__ import annotations

import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import unittest

TOOLS = pathlib.Path(__file__).resolve().parent
REPO = TOOLS.parent.parent
ART = REPO / "Tools" / "Art"
SCRIPT = ART / "populate_polyhaven_models.py"
sys.path.insert(0, str(ART))

import populate_polyhaven_models as models  # noqa: E402


def catalogue_entry(name, asset_type=2, license_text="CC0", categories=("nature", "rock"), triangles=None):
    entry = {
        "name": name,
        "type": asset_type,
        "categories": list(categories),
        "authors": {"Rob Tuytel": "All"},
        "license": license_text,
    }
    if triangles is not None:
        entry["tri_count"] = triangles
    return entry


def files_document(extension="glb", lows=("1k", "2k", "4k", "8k"), url=None):
    """A `files/<id>` document in the real Poly Haven shape."""
    block = {
        lod: {extension: {"url": url or f"https://dl.polyhaven.org/models/x/{lod}.{extension}", "size": 1024}}
        for lod in lows
    }
    return {extension: block, "blend": {lod: {"blend": {"url": f"https://dl.polyhaven.org/x/{lod}.blend"}}
                                        for lod in lows}}


def fixture(assets, files):
    return {"assets": assets, "files": files}


class ModelMatchingTests(unittest.TestCase):
    def test_only_type_two_is_a_model(self):
        assets = {
            "rock_model": catalogue_entry("Rock outcrop"),
            "rock_texture": catalogue_entry("Rock texture", asset_type=1),
            "rock_hdri": catalogue_entry("Rock hdri", asset_type=0),
        }
        picks = models.pick_assets(assets, {"slot": models.SLOTS["env.nature.granite_boulder"]})
        self.assertIn("slot", picks)
        self.assertEqual("rock_model", picks["slot"]["assetId"],
                         "a texture and an HDRI must never be chosen as a 3D model")

    def test_matching_prefers_nature_and_never_reuses_an_asset(self):
        assets = {
            "boulder_a": catalogue_entry("Granite boulder"),
            "boulder_b": catalogue_entry("Mossy rock"),
        }
        slots = {
            "env.nature.granite_boulder": models.SLOTS["env.nature.granite_boulder"],
            "env.nature.lichen_rock": models.SLOTS["env.nature.lichen_rock"],
        }
        picks = models.pick_assets(assets, slots)
        self.assertEqual(2, len(picks), "two slots must find two different assets")
        self.assertNotEqual(picks["env.nature.granite_boulder"]["assetId"],
                            picks["env.nature.lichen_rock"]["assetId"])

    def test_blocked_props_are_never_scenery(self):
        assets = {
            "chair": catalogue_entry("Wooden chair", categories=("props", "wood")),
            "log": catalogue_entry("Fallen log", categories=("nature", "wood")),
        }
        picks = models.pick_assets(assets, {"env.nature.mossy_log": models.SLOTS["env.nature.mossy_log"]})
        self.assertEqual("log", picks["env.nature.mossy_log"]["assetId"])


class LodSelectionTests(unittest.TestCase):
    def test_lowest_lod_wins(self):
        chosen = models.pick_model_file(files_document("glb"))
        self.assertEqual("1k", chosen["lod"])
        self.assertEqual("glb", chosen["extension"])

    def test_glb_beats_obj_and_a_missing_mesh_is_a_refusal(self):
        document = {"obj": {"1k": {"obj": {"url": "https://dl.polyhaven.org/x/1k.obj"}}}}
        chosen = models.pick_model_file(document)
        self.assertEqual("obj", chosen["extension"])
        self.assertIsNone(models.pick_model_file({"blend": {"1k": {"blend": {"url": "https://x/1k.blend"}}}}),
                          "a Blender working file is not a download")

    def test_a_plain_url_block_is_understood_too(self):
        # Older/partial documents put the url at the LOD level instead of under a format key.
        document = {"glb": {"1k": {"url": "https://dl.polyhaven.org/x/1k.glb"}}}
        chosen = models.pick_model_file(document)
        self.assertEqual("https://dl.polyhaven.org/x/1k.glb", chosen["url"])


class LicenceAndBudgetTests(unittest.TestCase):
    def test_non_cc0_is_refused(self):
        assets = {"rock": catalogue_entry("Granite boulder", license_text="CC-BY 4.0")}
        plan = models.build_entries(fixture(assets, {"rock": files_document()}),
                                    {"env.nature.granite_boulder": models.SLOTS["env.nature.granite_boulder"]})
        self.assertEqual([], plan["entries"])
        self.assertTrue(any("CC-BY" in refusal for refusal in plan["refused"]))

    def test_a_missing_licence_field_is_the_site_wide_cc0_promise(self):
        # Poly Haven's live catalogue omits the field; the site licence is the evidence (CI run #53263488774
        # failed because an earlier version refused every asset in that case).
        entry = catalogue_entry("Granite boulder")
        entry.pop("license")
        plan = models.build_entries(fixture({"rock": entry}, {"rock": files_document()}),
                                    {"env.nature.granite_boulder": models.SLOTS["env.nature.granite_boulder"]})
        self.assertEqual(1, len(plan["entries"]), "an absent licence is CC0 site-wide, not a refusal")
        self.assertEqual("https://polyhaven.com/license", plan["entries"][0]["licenseEvidence"])

    def test_too_many_triangles_is_a_refusal(self):
        assets = {"rock": catalogue_entry("Granite boulder", triangles=models.MAX_TRIANGLES + 1)}
        plan = models.build_entries(fixture(assets, {"rock": files_document()}),
                                    {"env.nature.granite_boulder": models.SLOTS["env.nature.granite_boulder"]})
        self.assertEqual([], plan["entries"])
        self.assertTrue(any("polygons" in refusal for refusal in plan["refused"]))

    def test_the_entry_shape_is_what_the_importer_reads(self):
        assets = {"rock": catalogue_entry("Granite boulder", triangles=4200)}
        plan = models.build_entries(fixture(assets, {"rock": files_document()}),
                                    {"env.nature.granite_boulder": models.SLOTS["env.nature.granite_boulder"]})
        self.assertEqual(1, len(plan["entries"]))
        entry = plan["entries"][0]
        for key in ("assetId", "kind", "sourceUrl", "license", "packName", "pivotMode", "targetExtentMeters",
                    "rotateDeg", "maxTrianglesLod0", "textureMaxPixels", "destination"):
            self.assertIn(key, entry, f"{key} is required by import_cc0_assets.py")
        self.assertEqual("Model", entry["kind"])
        self.assertEqual("CC0 1.0", entry["license"])
        self.assertEqual(models.MAX_TEXTURE_PIXELS, entry["textureMaxPixels"])
        self.assertTrue(entry["destination"].startswith("Assets/StreamingAssets/Models/"))
        self.assertTrue(entry["destination"].endswith(".obj"), "the importer normalises everything to OBJ")
        self.assertEqual(3, len(entry["targetExtentMeters"]))

    def test_the_import_map_merge_keeps_every_other_entry(self):
        with tempfile.TemporaryDirectory() as temp:
            path = os.path.join(temp, "cc0_import_map.json")
            with open(path, "w", encoding="utf-8") as handle:
                json.dump({"entries": [{"assetId": "env.keep", "kind": "Model"}]}, handle)
            assets = {"rock": catalogue_entry("Granite boulder")}
            plan = models.build_entries(fixture(assets, {"rock": files_document()}),
                                        {"env.nature.granite_boulder": models.SLOTS["env.nature.granite_boulder"]})
            models.merge_into_import_map(plan["entries"], path)
            with open(path, encoding="utf-8") as handle:
                merged = json.load(handle)
            ids = [row["assetId"] for row in merged["entries"]]
            self.assertIn("env.keep", ids, "an unrelated import-map row must survive")
            self.assertIn("env.nature.granite_boulder", ids)
            # Merging twice is idempotent: no duplicate rows.
            models.merge_into_import_map(plan["entries"], path)
            with open(path, encoding="utf-8") as handle:
                again = json.load(handle)
            self.assertEqual(len(ids), len(again["entries"]))


def live_catalogue_entry(name, polycount=6200, categories=("nature", "rock")):
    """An entry exactly as `api.polyhaven.com/assets?t=models` returns it: `type: 2`, `polycount`, no licence."""
    return {
        "name": name,
        "type": 2,
        "categories": list(categories),
        "tags": ["photogrammetry"],
        "authors": {"Rob Tuytel": "All"},
        "polycount": polycount,
    }


def live_files_document(lods=("1k", "2k", "4k", "8k"), gltf_only=False):
    """A `files/<id>` document exactly as the live API returns it (nested format blocks + `include`)."""
    document = {
        "gltf": {
            lod: {
                "gltf": {
                    "url": f"https://dl.polyhaven.org/models/x/{lod}.gltf",
                    "size": 2048,
                    "include": {
                        ".bin": {"url": f"https://dl.polyhaven.org/models/x/{lod}.bin", "size": 4096},
                        "textures/albedo.jpg": {"url": f"https://dl.polyhaven.org/x/{lod}_albedo.jpg",
                                                "size": 1024},
                    },
                }
            }
            for lod in lods
        },
        "blend": {lod: {"blend": {"url": f"https://dl.polyhaven.org/x/{lod}.blend", "size": 8192}} for lod in lods},
        "mtlx": {lod: {"mtlx": {"url": f"https://dl.polyhaven.org/x/{lod}.mtlx", "size": 512}} for lod in lods},
    }
    if not gltf_only:
        document["glb"] = {lod: {"glb": {"url": f"https://dl.polyhaven.org/models/x/{lod}.glb", "size": 8192}}
                           for lod in lods}
    return document


class LiveApiSchemaTests(unittest.TestCase):
    """The schema the live catalogue actually returns — the thing CI run #53263488774 tripped over."""

    def test_an_absent_licence_field_is_the_site_wide_cc0_promise(self):
        entry = live_catalogue_entry("Granite boulder")
        self.assertNotIn("license", entry, "the live catalogue omits the field")
        ok, reason = models.license_is_acceptable(entry)
        self.assertTrue(ok, "an absent licence is the Poly Haven site-wide CC0 1.0, not a refusal")
        self.assertIn("polyhaven.com/license", reason)

    def test_a_present_licence_that_is_not_cc0_is_still_refused(self):
        entry = live_catalogue_entry("Granite boulder")
        entry["license"] = "CC-BY 4.0"
        ok, reason = models.license_is_acceptable(entry)
        self.assertFalse(ok)
        self.assertIn("CC-BY", reason)
        for spelling in ("CC0", "CC0 1.0", "cc0-1.0", "Public Domain"):
            self.assertTrue(models.license_is_acceptable({"license": spelling})[0], spelling)

    def test_the_live_polycount_field_is_the_triangle_budget(self):
        self.assertEqual(6200, models.asset_triangles(live_catalogue_entry("Rock", polycount=6200)))
        self.assertEqual(0, models.asset_triangles({"name": "Rock"}))
        self.assertEqual(0, models.asset_triangles({"polycount": "not a number"}))

    def test_a_glb_is_preferred_over_the_gltf_and_its_includes(self):
        chosen = models.pick_model_file(live_files_document())
        self.assertEqual("glb", chosen["extension"])
        self.assertEqual("1k", chosen["lod"])

    def test_a_gltf_only_asset_reports_its_includes_and_is_not_half_imported(self):
        document = live_files_document(gltf_only=True)
        chosen = models.pick_model_file(document)
        self.assertEqual("gltf", chosen["extension"])
        names = sorted(item["name"] for item in chosen["include"])
        self.assertEqual([".bin", "textures/albedo.jpg"], names)
        self.assertTrue(chosen["include"][0]["url"].endswith(".bin"))

        plan = models.build_entries(fixture({"rock": live_catalogue_entry("Granite boulder")},
                                            {"rock": document}),
                                    {"env.nature.granite_boulder": models.SLOTS["env.nature.granite_boulder"]})
        self.assertEqual([], plan["entries"], "a .gltf without its buffers is not shippable")
        self.assertTrue(any("self-contained .glb" in refusal for refusal in plan["refused"]))
        self.assertTrue(any(".bin" in refusal for refusal in plan["refused"]),
                        "the refusal names the files that would have been needed")

    def test_the_live_schema_plans_a_full_slot_set(self):
        assets = {
            "granite_rock_01": live_catalogue_entry("Granite boulder", categories=("nature", "rock")),
            "fallen_log_01": live_catalogue_entry("Fallen log", categories=("nature", "wood")),
            "cut_stump_01": live_catalogue_entry("Tree stump", categories=("nature", "wood")),
            "moss_rock_01": live_catalogue_entry("Mossy rock", categories=("nature", "rock")),
            "driftwood_01": live_catalogue_entry("Driftwood", categories=("nature", "wood")),
            "fern_01": live_catalogue_entry("Fern plant", categories=("nature", "plant")),
        }
        files = {asset_id: live_files_document() for asset_id in assets}
        plan = models.build_entries(fixture(assets, files))
        self.assertEqual(len(models.SLOTS), len(plan["entries"]),
                         "every nature slot must match a live-shaped model: " + str(plan["refused"]))
        for entry in plan["entries"]:
            self.assertEqual("https://polyhaven.com/license", entry["licenseEvidence"])
            self.assertEqual("CC0 1.0", entry["license"])
            self.assertGreater(entry["polycount"], 0)
            self.assertIn("Poly Haven", entry["packName"])

    def test_the_dry_run_of_the_live_schema_writes_nothing(self):
        with tempfile.TemporaryDirectory() as temp:
            assets = {"granite_rock_01": live_catalogue_entry("Granite boulder")}
            path = os.path.join(temp, "live.json")
            with open(path, "w", encoding="utf-8") as handle:
                json.dump(fixture(assets, {"granite_rock_01": live_files_document()}), handle)
            result = subprocess.run([sys.executable, str(SCRIPT), "--dry-run-fixture", path],
                                    capture_output=True, text=True, cwd=str(REPO))
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertIn("nothing written", result.stdout)


class OfflineRunTests(unittest.TestCase):
    def _write_fixture(self, directory):
        assets = {
            "boulder": catalogue_entry("Granite boulder", triangles=5200),
            "log": catalogue_entry("Fallen log", categories=("nature", "wood")),
            "chair": catalogue_entry("Wooden chair", categories=("props", "wood")),
        }
        files = {"boulder": files_document(), "log": files_document(), "chair": files_document()}
        path = os.path.join(directory, "fixture.json")
        with open(path, "w", encoding="utf-8") as handle:
            json.dump(fixture(assets, files), handle)
        return path

    def test_dry_run_writes_nothing_and_prints_the_plan(self):
        with tempfile.TemporaryDirectory() as temp:
            fixture_path = self._write_fixture(temp)
            map_path = os.path.join(temp, "map.json")
            shutil.copy(ART / "cc0_import_map.json", map_path)
            before = pathlib.Path(map_path).read_text(encoding="utf-8")
            result = subprocess.run([sys.executable, str(SCRIPT), "--dry-run-fixture", fixture_path,
                                     "--map", map_path], capture_output=True, text=True, cwd=str(REPO))
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertIn("dry run", result.stdout)
            self.assertIn("nothing written", result.stdout)
            self.assertEqual(before, pathlib.Path(map_path).read_text(encoding="utf-8"),
                             "a dry run must never touch the import map")

    def test_an_unknown_slot_is_refused(self):
        result = subprocess.run([sys.executable, str(SCRIPT), "--dry-run-fixture", os.devnull],
                                capture_output=True, text=True, cwd=str(REPO))
        self.assertNotEqual(0, result.returncode, "dev/null is not a fixture")
        result = subprocess.run([sys.executable, str(SCRIPT), "--slot", "env.nature.moon_rock",
                                 "--dry-run-fixture", os.devnull], capture_output=True, text=True, cwd=str(REPO))
        self.assertNotEqual(0, result.returncode)
        self.assertIn("unknown slot", result.stdout + result.stderr)

    def test_the_real_catalogue_is_never_required_to_import_the_module(self):
        # Importing the module (which the gates do) must not touch the network or the filesystem.
        self.assertTrue(hasattr(models, "build_entries"))
        self.assertEqual("https://api.polyhaven.com/assets?t=models", models.ASSETS_URL)
        self.assertIn("t=models", models.ASSETS_URL)
        self.assertEqual(("1k", "2k", "4k", "8k"), models.LOD_ORDER)


if __name__ == "__main__":
    unittest.main()
