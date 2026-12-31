#!/usr/bin/env python3
"""Tests for the CC0 preservation guard in ``Tools/Art/generate_streaming_assets.py``.

Phase M5 imports real CC0 meshes into the same 60-row streaming manifest the deterministic
generator owns. Rebuilding one of those rows would swap pinned third-party art for project
geometry while the provenance columns still claimed CC0, so the guard is a licensing
invariant (LEGAL-01), not a convenience: these tests pin it down.

Everything here is synthetic and writes only into temporary directories.
"""

import csv
import json
import os
import sys
import tempfile
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Art"))

import generate_streaming_assets as generator  # noqa: E402

CC0 = "CC0 1.0"
PROJECT = generator.PROJECT_OWNED_LICENSE


def row(asset_id, license_text):
    """A minimal streaming_assets.json row in the shape both tools read and write."""
    return {
        "id": asset_id,
        "name": asset_id,
        "category": "prop",
        "relativePath": "Models/{}.obj".format(asset_id.replace(".", "_")),
        "format": "obj",
        "required": True,
        "pivotConvention": "ground_datum_y0",
        "vertexCount": 3,
        "uvCount": 3,
        "normalCount": 1,
        "triangleCount": 120,
        "maxTrianglesLod0": 1500,
        "boundsMin": [0.0, 0.0, 0.0],
        "boundsMax": [1.0, 1.0, 1.0],
        "sha256": "0" * 64,
        "license": license_text,
        "generator": "Tools/Art/import_cc0_assets.py" if license_text != PROJECT
        else "Tools/Art/generate_streaming_assets.py",
    }


class PreservedImportsTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="wf-generator-")

    def write_manifest(self, rows):
        path = os.path.join(self.dir, "streaming_assets.json")
        with open(path, "w", encoding="utf-8") as handle:
            json.dump(rows, handle, indent=2)
        return path

    def test_preserved_imports_returns_only_rows_the_importer_owns(self):
        path = self.write_manifest([
            row("env.prop.relay_tower", PROJECT),
            row("env.landmark.watchtower", CC0),
            row("veh.scout.s1.chassis", CC0),
        ])
        preserved = generator.preserved_imports(path)
        self.assertEqual(sorted(preserved), ["env.landmark.watchtower", "veh.scout.s1.chassis"])
        self.assertEqual(preserved["env.landmark.watchtower"]["license"], CC0)

    def test_preserved_imports_is_empty_without_a_manifest(self):
        self.assertEqual(generator.preserved_imports(os.path.join(self.dir, "missing.json")), {})

    def test_a_blank_license_also_hands_the_asset_back_to_the_builders(self):
        # A row with no license is not provably project-owned, so the guard keeps it rather than
        # silently claiming it for the generator.
        path = self.write_manifest([row("env.prop.creek_gauge", "")])
        self.assertIn("env.prop.creek_gauge", generator.preserved_imports(path))


class GenerateAssetsTests(unittest.TestCase):
    """Runs the real spec list but writes every artefact into a temporary directory."""

    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="wf-generator-")
        self.models = os.path.join(self.dir, "Models")
        self.manifest = os.path.join(self.dir, "streaming_assets.json")
        self.csv_path = os.path.join(self.dir, "ASSET_MANIFEST.csv")
        spec = generator.ASSET_SPECS[0]
        self.imported = row(spec["id"], CC0)
        self.imported["sha256"] = "f" * 64
        with open(self.csv_path, "w", newline="", encoding="utf-8") as handle:
            writer = csv.writer(handle, lineterminator="\n")
            writer.writerow(generator.ASSET_MANIFEST_HEADER)
            writer.writerow([spec["id"], generator.ASSET_MANIFEST_KIND, "imported CC0 mesh",
                             "https://github.com/shorepine/kenney/blob/3694c6879e487c108f55677be7dd2ca75b07cc3b/3d/car/suv.glb",
                             CC0, "Kenney · Car Kit · 806 tris · sha256 " + "f" * 64,
                             "Imported", "kenney/3d/car/suv.glb"])

    def test_a_cc0_row_is_copied_through_and_its_obj_is_never_written(self):
        preserved = {self.imported["id"]: self.imported}
        rows, written = generator.generate_assets(preserved=preserved, models_dir=self.models,
                                                  manifest_path=self.manifest,
                                                  manifest_csv=self.csv_path)
        by_id = {entry["id"]: entry for entry in rows}
        self.assertEqual(by_id[self.imported["id"]], self.imported,
                         "the imported row must survive byte-for-byte")
        self.assertEqual(written, len(generator.ASSET_SPECS) - 1)
        self.assertEqual(len(rows), len(generator.ASSET_SPECS),
                         "the streaming manifest still lists all 60 assets")
        spec = generator.ASSET_SPECS[0]
        self.assertFalse(os.path.exists(os.path.join(self.models, spec["filename"])),
                         "the generator must not rebuild an imported mesh")

    def test_generated_rows_stay_project_owned(self):
        rows, _ = generator.generate_assets(models_dir=self.models, manifest_path=self.manifest,
                                            manifest_csv=self.csv_path)
        for entry in rows:
            self.assertEqual(entry["license"], PROJECT)
            self.assertEqual(entry["generator"], "Tools/Art/generate_streaming_assets.py")
            self.assertLessEqual(entry["triangleCount"], entry["maxTrianglesLod0"])

    def test_the_csv_row_of_an_import_is_preserved(self):
        preserved = {self.imported["id"]: self.imported}
        generator.generate_assets(preserved=preserved, models_dir=self.models,
                                  manifest_path=self.manifest, manifest_csv=self.csv_path)
        with open(self.csv_path, newline="", encoding="utf-8") as handle:
            csv_rows = list(csv.DictReader(handle))
        imported = [entry for entry in csv_rows if entry["asset_id"] == self.imported["id"]]
        self.assertEqual(len(imported), 1)
        self.assertEqual(imported[0]["license"], CC0)
        self.assertIn("/shorepine/kenney/blob/", imported[0]["source"])
        self.assertTrue(imported[0]["provenance"].startswith("Kenney"), imported[0]["provenance"])


if __name__ == "__main__":
    unittest.main()
