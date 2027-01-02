#!/usr/bin/env python3
"""Tests for the Phase G2 ground-texture gate and the owner-machine fetch helper.

Both are pure standard library, so everything here is synthetic: real PNG/JPEG headers built byte by byte,
and a ``file://`` URL standing in for the CC0 pack host this sandbox cannot reach.
"""

import contextlib
import csv
import hashlib
import io
import json
import os
import struct
import sys
import tempfile
import unittest
import urllib.error
from unittest import mock
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Build"))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Art"))

import check_ground_textures as gate  # noqa: E402
import fetch_cc0_textures as fetcher  # noqa: E402
import populate_polyhaven_1k as populate  # noqa: E402


def png_bytes(width, height):
    """A real, minimal 8-bit greyscale PNG of the requested size."""

    def chunk(kind, payload):
        body = kind + payload
        return struct.pack(">I", len(payload)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    raw = b"\x00" * (width * height)  # one filter byte (0) per row, nothing more: valid enough for a header
    rows = b"".join(b"\x00" + b"\x00" * width for _ in range(height))
    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 0, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows or raw))
            + chunk(b"IEND", b""))


def jpeg_bytes(width, height):
    """SOI + APP0 + SOF0 + EOI: enough for a header parser, and what a real JPEG starts with."""
    sof = b"\xff\xc0" + struct.pack(">H", 17) + bytes([8]) + struct.pack(">HH", height, width) + bytes([3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1])
    app0 = b"\xff\xe0" + struct.pack(">H", 16) + b"JFIF\x00\x01\x01\x00\x00\x01\x00\x01\x00\x00"
    return b"\xff\xd8" + app0 + sof + b"\xff\xd9"


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as handle:
        handle.write(data)
    return path


class GroundTextureGateTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="wd-tex-")
        self.root = os.path.join(self.tmp, "Textures")
        os.makedirs(os.path.join(self.root, "Ground"), exist_ok=True)
        self.manifest = os.path.join(self.tmp, "ASSET_MANIFEST.csv")
        self.ids = ["asphalt_broken", "dirt_trail", "gravel", "granite_rock",
                    "mud_wetland", "sand_dune", "snow_packed", "ice_surface"]

    def add_manifest_row(self, slot, digest, license_text="CC0 1.0",
                         source="https://example.invalid/pack/file.png"):
        rows = []
        header = ["asset_id", "kind", "description", "source", "license", "provenance", "status", "notes"]
        if os.path.exists(self.manifest):
            with open(self.manifest, "r", encoding="utf-8", newline="") as handle:
                reader = csv.DictReader(handle)
                rows = [dict(row) for row in reader]
        rows = [row for row in rows if row.get("asset_id") != "tex." + slot]
        rows.append({
            "asset_id": "tex." + slot, "kind": "Texture", "description": slot,
            "source": source, "license": license_text,
            "provenance": f"pack · sha256 {digest}", "status": "Imported", "notes": slot,
        })
        with open(self.manifest, "w", encoding="utf-8", newline="") as handle:
            writer = csv.DictWriter(handle, fieldnames=header, lineterminator="\n")
            writer.writeheader()
            for row in rows:
                writer.writerow({key: row.get(key, "") for key in header})

    # --------------------------------------------------------------------------- the empty folder

    def test_the_repository_ships_no_textures_and_passes(self):
        self.assertEqual([], gate.check())
        # And the folder exists, with the README the owner needs.
        readme = os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Textures", "Ground", "README.txt")
        self.assertTrue(os.path.exists(readme))
        self.assertEqual([], gate.check(os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Textures")))

    def test_ground_material_ids_come_from_the_csharp_rule(self):
        ids = gate.ground_material_ids()
        self.assertEqual(self.ids, ids, "the validator must read the same table the game reads")
        self.assertEqual(24, len(gate.known_slots(ids)))

    # ---------------------------------------------------------------------------------- the size cap

    def test_a_1024_texture_passes(self):
        path = write(os.path.join(self.root, "Ground", "mud_wetland_albedo.png"), png_bytes(1024, 1024))
        self.add_manifest_row("mud_wetland_albedo", gate.sha256_of(path))
        self.assertEqual([], gate.check(self.root, self.manifest, self.ids))

    def test_a_2048_texture_is_rejected(self):
        path = write(os.path.join(self.root, "Ground", "mud_wetland_normal.png"), png_bytes(2048, 2048))
        self.add_manifest_row("mud_wetland_normal", gate.sha256_of(path))
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("mobile cap" in problem for problem in problems), problems)

    def test_a_wide_texture_is_rejected_too(self):
        path = write(os.path.join(self.root, "Ground", "gravel_albedo.png"), png_bytes(2048, 512))
        self.add_manifest_row("gravel_albedo", gate.sha256_of(path))
        self.assertTrue(any("mobile cap" in problem for problem in gate.check(self.root, self.manifest, self.ids)))

    def test_jpeg_headers_are_read(self):
        path = write(os.path.join(self.root, "Ground", "sand_dune_albedo.jpg"), jpeg_bytes(1024, 512))
        self.assertEqual((1024, 512), gate.image_size(path))

    def test_a_corrupt_file_is_reported(self):
        write(os.path.join(self.root, "Ground", "gravel_normal.png"), b"not really a png")
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("header" in problem for problem in problems), problems)

    # ------------------------------------------------------------------------------- the naming rule

    def test_a_texture_outside_the_ground_whitelist_is_rejected(self):
        write(os.path.join(self.root, "Ground", "brick_wall_albedo.png"), png_bytes(256, 256))
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("not a ground slot" in problem for problem in problems), problems)

    def test_a_non_image_file_in_the_folder_is_rejected(self):
        write(os.path.join(self.root, "Ground", "notes.md"), b"hello")
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("not an image" in problem for problem in problems), problems)

    def test_the_readme_is_ignored(self):
        write(os.path.join(self.root, "Ground", "README.txt"), b"readme")
        self.assertEqual([], gate.check(self.root, self.manifest, self.ids))

    # --------------------------------------------------------------------------------- the licence

    def test_a_missing_manifest_row_is_rejected(self):
        write(os.path.join(self.root, "Ground", "gravel_albedo.png"), png_bytes(512, 512))
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("no 'tex.gravel_albedo' row" in problem for problem in problems), problems)

    def test_a_cc_by_row_is_rejected(self):
        path = write(os.path.join(self.root, "Ground", "gravel_albedo.png"), png_bytes(512, 512))
        self.add_manifest_row("gravel_albedo", gate.sha256_of(path), license_text="CC-BY 4.0")
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("CC0 1.0" in problem for problem in problems), problems)

    def test_a_non_url_source_is_rejected(self):
        path = write(os.path.join(self.root, "Ground", "gravel_albedo.png"), png_bytes(512, 512))
        self.add_manifest_row("gravel_albedo", gate.sha256_of(path), source="somewhere on my disk")
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("download URL" in problem for problem in problems), problems)

    def test_a_hash_that_does_not_match_the_file_is_rejected(self):
        write(os.path.join(self.root, "Ground", "gravel_albedo.png"), png_bytes(512, 512))
        self.add_manifest_row("gravel_albedo", "0" * 64)
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("SHA-256" in problem for problem in problems), problems)

    def test_a_row_without_a_hash_is_rejected(self):
        path = write(os.path.join(self.root, "Ground", "gravel_albedo.png"), png_bytes(512, 512))
        self.add_manifest_row("gravel_albedo", "no hash recorded")
        problems = gate.check(self.root, self.manifest, self.ids)
        self.assertTrue(any("records no SHA-256" in problem for problem in problems), problems)


class TextureFetchHelperTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="wd-texfetch-")
        self.payload = png_bytes(256, 256)
        self.source = write(os.path.join(self.tmp, "pack", "mud_wetland_albedo.png"), self.payload)
        self.digest = hashlib.sha256(self.payload).hexdigest()

    def entry(self, **overrides):
        base = {
            "slot": "mud_wetland_albedo",
            "url": "file://" + self.source,
            "packName": "Example CC0 Pack",
            "author": "Example Author",
            "license": "CC0 1.0",
            "sha256": self.digest,
        }
        base.update(overrides)
        return base

    def test_a_cc0_licensed_entry_fetches_and_verifies(self):
        staged, digest = fetcher.fetch(self.entry(), staging=self.tmp)
        self.assertTrue(os.path.exists(staged))
        self.assertEqual(self.digest, digest)

    def test_cc_by_is_refused_before_any_download(self):
        with self.assertRaises(fetcher.FetchError_) as caught:
            fetcher.fetch(self.entry(license="CC-BY 4.0"), staging=self.tmp)
        self.assertIn("CC0 1.0", str(caught.exception))
        self.assertFalse(os.path.exists(fetcher.staged_path(self.entry(), self.tmp)))

    def test_a_missing_license_is_refused(self):
        entry = self.entry()
        entry.pop("license")
        with self.assertRaises(fetcher.FetchError_):
            fetcher.fetch(entry, staging=self.tmp)

    def test_a_relative_url_is_refused(self):
        with self.assertRaises(fetcher.FetchError_):
            fetcher.fetch(self.entry(url="some-pack/mud.png"), staging=self.tmp)

    def test_a_wrong_extension_is_refused(self):
        with self.assertRaises(fetcher.FetchError_):
            fetcher.fetch(self.entry(url="file://" + self.source.replace(".png", ".zip")), staging=self.tmp)

    def test_a_hash_mismatch_is_refused_and_nothing_is_kept(self):
        with self.assertRaises(fetcher.FetchError_) as caught:
            fetcher.fetch(self.entry(sha256="a" * 64), staging=self.tmp)
        self.assertIn("does not match", str(caught.exception))
        self.assertFalse(os.path.exists(fetcher.staged_path(self.entry(), self.tmp)))

    def test_an_unpinned_entry_needs_accept_new(self):
        entry = self.entry(sha256="")
        with self.assertRaises(fetcher.FetchError_) as caught:
            fetcher.fetch(entry, staging=self.tmp)
        self.assertIn("--accept-new", str(caught.exception))
        staged, digest = fetcher.fetch(entry, staging=self.tmp, accept_new=True)
        self.assertEqual(self.digest, digest)
        self.assertTrue(os.path.exists(staged))

    def test_install_copies_the_file_and_writes_a_manifest_row(self):
        staged, _ = fetcher.fetch(self.entry(), staging=self.tmp)
        destination = os.path.join(self.tmp, "Ground")
        manifest = os.path.join(self.tmp, "ASSET_MANIFEST.csv")
        target, digest = fetcher.install("mud_wetland_albedo", staged, self.entry(),
                                         destination=destination, manifest=manifest)
        self.assertEqual(self.digest, digest)
        self.assertTrue(os.path.exists(target))
        with open(manifest, "r", encoding="utf-8", newline="") as handle:
            rows = list(csv.DictReader(handle))
        self.assertEqual(1, len(rows))
        self.assertEqual("tex.mud_wetland_albedo", rows[0]["asset_id"])
        self.assertEqual("CC0 1.0", rows[0]["license"])
        self.assertIn(self.digest, rows[0]["provenance"])
        self.assertIn("Example CC0 Pack", rows[0]["provenance"])

    def test_verify_reports_a_missing_install_and_accepts_a_good_one(self):
        entry = self.entry()
        destination = os.path.join(self.tmp, "Ground")
        manifest = os.path.join(self.tmp, "ASSET_MANIFEST.csv")
        self.assertTrue(fetcher.verify("mud_wetland_albedo", entry, destination, manifest),
                        "nothing installed yet, so verify must complain")

        staged, _ = fetcher.fetch(entry, staging=self.tmp)
        fetcher.install("mud_wetland_albedo", staged, entry, destination=destination, manifest=manifest)
        self.assertEqual([], fetcher.verify("mud_wetland_albedo", entry, destination, manifest))

        # A tampered file must be caught by the pinned hash.
        installed = os.path.join(destination, "mud_wetland_albedo.png")
        with open(installed, "ab") as handle:
            handle.write(b"tampered")
        self.assertTrue(fetcher.verify("mud_wetland_albedo", entry, destination, manifest))

    def test_the_repository_source_list_is_honest_about_what_it_pins(self):
        """The list is either empty or fully pinned — never a half-claim.

        It shipped empty until Phase M5's one-tap fetch ran for real (run 53243147966 fixed, then PR #88 merged the
        verified set). What has to hold either way: every entry is a CC0 1.0 file at an https URL, carries a
        64-character SHA-256 of a byte stream somebody actually downloaded, names a real ground slot, and the
        manifest on disk agrees with it.
        """
        entries = fetcher.load_sources()
        with open(fetcher.SOURCES, "r", encoding="utf-8") as handle:
            data = json.load(handle)
        self.assertIn("_schema", data)
        self.assertEqual(entries, data["entries"])
        known_slots = set(gate.known_slots(gate.ground_material_ids()))
        for entry in entries:
            fetcher.validate(entry)                 # licence, URL scheme, extension, hash shape
            self.assertIn(entry["slot"], known_slots, entry["slot"] + " is not a ground slot")
            self.assertTrue(entry["url"].startswith("https://"), entry["url"])
            self.assertEqual("CC0 1.0", entry["license"])
            self.assertRegex(entry["sha256"], r"^[0-9a-f]{64}$")

    def test_the_gate_suite_runs_the_texture_check(self):
        with open(os.path.join(ROOT, "Tools", "Build", "run_all_checks.py"), "r", encoding="utf-8") as handle:
            source = handle.read()
        self.assertIn("check_ground_textures.py", source)


if __name__ == "__main__":
    unittest.main()


# --------------------------------------------------------------------------------------- Poly Haven planner
#
# The Poly Haven API is unreachable from the development sandbox, so the planner is tested against a synthetic
# fixture shaped exactly like the two live endpoints. The fixture is generated here (never downloaded) and
# covers every ground surface, a decoy that only offers `nor_dx`, a decoy that only offers 2K, and a decoy that
# is the wrong licence — the three ways a live catalogue can hand you a file you must not ship.


def polyhaven_fixture(material_ids=None):
    ids = material_ids or gate.ground_material_ids()
    assets, files = {}, {}
    for material_id in ids:
        asset_id = material_id.replace("_", "")
        name = material_id.replace("_", " ").title()
        assets[asset_id] = {"name": name, "type": "texture", "license": "CC0",
                            "category": "terrain", "tags": [material_id.split("_")[0], "seamless"],
                            "authors": ["Synthetic Author"]}
        files[asset_id] = {
            "Diffuse": {"1k": {"url": f"https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/{asset_id}/{asset_id}_diff_1k.jpg",
                               "size": 1024}},
            "nor_gl": {"1k": {"url": f"https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/{asset_id}/{asset_id}_nor_gl_1k.jpg",
                              "size": 1024}},
            "Rough": {"1k": {"url": f"https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/{asset_id}/{asset_id}_rough_1k.jpg",
                             "size": 1024}},
        }
    return {"assets": assets, "files": files}


class PolyHavenPlannerTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="wd-polyhaven-")
        self.ids = gate.ground_material_ids()

    def plan(self, documents=None, material_ids=None):
        return populate.build_entries(documents or polyhaven_fixture(self.ids), material_ids or self.ids)

    def test_all_eight_surfaces_get_a_diffuse_and_an_opengl_normal(self):
        plan = self.plan()
        self.assertEqual([], plan["unmatched"])
        self.assertEqual([], plan["refused"])
        slots = sorted(entry["slot"] for entry in plan["entries"])
        expected = sorted(f"{material_id}_{suffix}" for material_id in self.ids
                          for suffix in ("albedo", "normal"))
        self.assertEqual(expected, slots)
        for entry in plan["entries"]:
            self.assertEqual("CC0 1.0", entry["license"])
            self.assertTrue(entry["enabled"])
            self.assertEqual("1k", entry["resolution"])
            self.assertIn("_nor_gl_1k" if entry["slot"].endswith("_normal") else "_diff_1k", entry["url"])
            self.assertEqual("", entry["sha256"], "the hash is pinned by the fetch step, never guessed")

    def test_a_directx_normal_map_is_refused(self):
        documents = polyhaven_fixture(self.ids)
        for material_id, asset_id in ((i, i.replace("_", "")) for i in self.ids):
            documents["files"][asset_id]["nor_gl"] = {}
            documents["files"][asset_id]["nor_dx"] = documents["files"][asset_id].pop("nor_gl", None) or {}
            documents["files"][asset_id]["nor_dx"] = {
                "1k": {"url": f"https://dl.polyhaven.org/{asset_id}_nor_dx_1k.jpg", "size": 1024}}
            break
        plan = self.plan(documents)
        self.assertEqual(1, len(plan["refused"]))
        self.assertIn("nor_gl", plan["refused"][0])
        for entry in plan["entries"]:
            self.assertNotIn("nor_dx", entry["url"])

    def test_a_2k_only_asset_is_refused_rather_than_downscaled_silently(self):
        documents = polyhaven_fixture(self.ids)
        first = self.ids[0].replace("_", "")
        documents["files"][first]["Diffuse"] = {"2k": {"url": "https://dl.polyhaven.org/2k_diff.jpg", "size": 2048}}
        plan = self.plan(documents)
        self.assertEqual(1, len(plan["refused"]))
        self.assertIn("1K Diffuse", plan["refused"][0])

    def test_a_map_that_declares_more_than_1024_pixels_is_refused(self):
        documents = polyhaven_fixture(self.ids)
        first = self.ids[0].replace("_", "")
        documents["files"][first]["Diffuse"] = {
            "1k": {"url": "https://dl.polyhaven.org/oversized_1k.jpg", "width": 2048, "height": 2048}}
        with self.assertRaises(populate.PopulateError_) as caught:
            self.plan(documents)
        self.assertIn("1024", str(caught.exception))

    def test_a_non_cc0_asset_is_refused(self):
        documents = polyhaven_fixture(self.ids)
        first = self.ids[0].replace("_", "")
        documents["assets"][first]["license"] = "CC-BY 4.0"
        plan = self.plan(documents)
        self.assertEqual(1, len(plan["refused"]))
        self.assertIn("CC-BY 4.0", plan["refused"][0])
        self.assertNotIn(first, " ".join(entry["url"] for entry in plan["entries"]
                                         if entry["slot"].startswith(self.ids[0] + "_")))

    def test_a_wall_or_carpet_asset_cannot_win_a_ground_slot(self):
        documents = polyhaven_fixture(self.ids)
        documents["assets"]["carpet_wool"] = {"name": "Carpet Wool", "type": "texture", "license": "CC0",
                                              "category": "indoor", "tags": ["carpet", "seamless", "fabric"]}
        plan = self.plan(documents)
        names = " ".join(entry["polyhavenAsset"] for entry in plan["entries"])
        self.assertNotIn("carpet_wool", names)

    def test_a_refused_surface_does_not_block_the_others(self):
        documents = polyhaven_fixture(self.ids)
        first = self.ids[0].replace("_", "")
        documents["files"][first] = {"Diffuse": {}, "nor_gl": {}}
        plan = self.plan(documents)
        self.assertEqual(1, len(plan["refused"]))
        self.assertEqual((len(self.ids) - 1) * 2, len(plan["entries"]))

    def test_the_plan_is_deterministic(self):
        first = self.plan()
        second = self.plan()
        self.assertEqual([e["slot"] for e in first["entries"]], [e["slot"] for e in second["entries"]])
        self.assertEqual([e["polyhavenAsset"] for e in first["entries"]],
                         [e["polyhavenAsset"] for e in second["entries"]])

    def test_the_dry_run_fixture_mode_writes_nothing_and_touches_no_network(self):
        fixture = os.path.join(self.tmp, "polyhaven-fixture.json")
        with open(fixture, "w", encoding="utf-8") as handle:
            json.dump(polyhaven_fixture(self.ids), handle)

        def exploding(*_args, **_kwargs):
            raise AssertionError("the dry run must not open a socket")

        original = populate.http_json
        original_sources = populate.SOURCES
        populate.http_json = exploding
        try:
            sources = os.path.join(self.tmp, "cc0_texture_sources.json")
            with contextlib.redirect_stdout(io.StringIO()) as printed:
                status = populate.main(["--dry-run-fixture", fixture, "--sources", sources])
            self.assertIn("dry run:", printed.getvalue(), "the plan is printed, not written")
            self.assertEqual(0, status)
            self.assertFalse(os.path.exists(sources), "a dry run must not write the source list")
        finally:
            populate.http_json = original
            populate.SOURCES = original_sources

    def test_the_source_list_the_fetcher_reads_is_the_one_this_writes(self):
        plan = self.plan()
        path = os.path.join(self.tmp, "cc0_texture_sources.json")
        populate.write_sources(plan["entries"], path)
        with open(path, "r", encoding="utf-8") as handle:
            data = json.load(handle)
        self.assertEqual(len(plan["entries"]), len(data["entries"]))
        # The fetcher's own validator must accept every planned entry before a byte is downloaded.
        for entry in data["entries"]:
            fetcher.validate(entry)

    def test_the_planner_writes_the_shape_the_fetcher_reads(self):
        # Whatever the shipped list now contains (empty, or the verified set PR #88 merged), every entry in it must
        # pass the fetcher's own validator — the planner is not allowed to write a claim the fetch step would refuse.
        with open(populate.SOURCES, "r", encoding="utf-8") as handle:
            shipped = json.load(handle)
        for entry in shipped.get("entries", []):
            fetcher.validate(entry)
            self.assertEqual("CC0 1.0", entry["license"])


# ------------------------------------------------------------------------- the live api.polyhaven.com schema
#
# The first `Fetch CC0 Ground Textures` run (53243147966) failed at step 4 because this planner had been written
# against a schema imagined from Poly Haven's documentation rather than the JSON the API actually returns. The
# live schema differs in five ways, all of them load-bearing:
#
#   * `"type"` is an integer: 0 = HDRI, 1 = texture, 2 = model — not the string "texture";
#   * categories arrive as `"categories": [...]`, a list, not `"category"`;
#   * `"authors"` is a dict of name -> contribution role, not a list;
#   * a map is `{"1k": {"jpg": {...}, "png": {...}, "exr": {...}}}` — a dict of formats, not a flat entry;
#   * `"size"` inside a format block is **bytes of file**, not pixels.
#
# And the catalogue lists ~880 textures: fetching `files/<id>` for every one of them is what killed the run.
# `live_polyhaven_catalogue()` is that response, verbatim in shape, for eight surfaces plus distractors.


def live_polyhaven_map(asset_id, kind, byte_size=952076):
    """One `files/<id>` map block in the real nested shape (jpg + png + exr)."""
    stem = f"https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/{asset_id}/{asset_id}_{kind}_1k"
    return {
        "1k": {
            "jpg": {"size": byte_size, "url": stem + ".jpg", "md5": "0" * 32},
            "png": {"size": byte_size * 6, "url": stem + ".png", "md5": "1" * 32},
            "exr": {"size": byte_size * 2, "url": stem + ".exr", "md5": "2" * 32},
        }
    }


def live_polyhaven_catalogue(material_ids=None):
    """`assets?t=textures` + `files/<id>` in the exact live shape, with distractors that must not win."""
    ids = material_ids or gate.ground_material_ids()
    assets, files = {}, {}
    for material_id in ids:
        asset_id = material_id.replace("_", "")
        assets[asset_id] = {
            "name": material_id.replace("_", " ").title(),
            "type": 1,
            "categories": [material_id.split("_")[0], "outdoor", "floor"],
            "tags": [material_id.split("_")[0], "seamless"],
            "authors": {"Rob Tuytel": "All"},
            "license": "CC0",
        }
        files[asset_id] = {"Diffuse": live_polyhaven_map(asset_id, "diff"),
                           "nor_gl": live_polyhaven_map(asset_id, "nor_gl"),
                           "Rough": live_polyhaven_map(asset_id, "rough")}
    # Distractors the live catalogue really contains, in the live shape.
    for asset_id, type_code, categories in (
            ("studio_small_09", 0, ["indoor", "studio"]),          # an HDRI
            ("potted_plant_04", 2, ["indoor", "plant"]),           # a model
            ("carpet_wool_09", 1, ["carpet", "fabric", "indoor"]),  # a texture, but not ground
            ("wood_floor_deck", 1, ["wood_floor", "indoor"])):
        assets[asset_id] = {"name": asset_id.replace("_", " ").title(), "type": type_code,
                            "categories": categories, "tags": categories,
                            "authors": {"Rob Tuytel": "All"}, "license": "CC0"}
        files[asset_id] = {"Diffuse": live_polyhaven_map(asset_id, "diff")}
    return {"assets": assets, "files": files}


class FakePolyHavenApi:
    """A urlopen stand-in that counts requests, so a test can prove 880 were not made."""

    class _Response:
        def __init__(self, payload):
            self._payload = payload

        def read(self):
            return self._payload

        def __enter__(self):
            return self

        def __exit__(self, *_exc):
            return False

    def __init__(self, documents):
        self.documents = documents
        self.calls = []

    def __call__(self, request, timeout=30):
        url = getattr(request, "full_url", str(request))
        self.calls.append(url)
        for asset_id, document in (self.documents.get("files") or {}).items():
            if url.endswith("/files/" + asset_id):
                return self._Response(json.dumps(document).encode("utf-8"))
        if "assets?t=textures" in url:
            return self._Response(json.dumps(self.documents["assets"]).encode("utf-8"))
        raise AssertionError(f"unexpected request: {url}")

    @property
    def files_calls(self):
        return [url for url in self.calls if "/files/" in url]


class LivePolyHavenSchemaTests(unittest.TestCase):
    def setUp(self):
        self.ids = gate.ground_material_ids()
        self.documents = live_polyhaven_catalogue(self.ids)
        self.api = FakePolyHavenApi(self.documents)

    def load(self):
        with contextlib.redirect_stdout(io.StringIO()):
            return populate.load_live(opener=self.api, material_ids=self.ids)

    def test_the_catalogue_is_fetched_once_and_files_only_for_the_matched_assets(self):
        self.load()
        self.assertEqual(1, len([url for url in self.api.calls if "assets?t=textures" in url]))
        self.assertLessEqual(len(self.api.files_calls), len(self.ids),
                             "one files request per matched asset, never one per catalogue entry")
        self.assertEqual(len(self.api.files_calls), len(set(self.api.files_calls)))
        self.assertLess(len(self.api.files_calls), len(self.documents["assets"]),
                        "the catalogue has distractors, so files calls must be fewer than catalogue entries")
        for url in self.api.files_calls:
            self.assertNotIn("studio_small_09", url)
            self.assertNotIn("potted_plant_04", url)
            self.assertNotIn("carpet_wool_09", url)

    def test_an_integer_type_of_one_is_a_texture_and_zero_and_two_are_not(self):
        assets = self.documents["assets"]
        keywords = populate.KEYWORDS["sand_dune"]
        sand = {k: v for k, v in assets.items() if k == "sanddune"}
        self.assertGreater(populate.score_asset("sanddune", sand["sanddune"], keywords), 0)
        self.assertEqual(0, populate.score_asset("hdri", {"name": "Sand Dune", "type": 0,
                                                          "categories": ["sand"]}, keywords))
        self.assertEqual(0, populate.score_asset("model", {"name": "Sand Dune", "type": 2,
                                                           "categories": ["sand"]}, keywords))
        self.assertGreater(populate.score_asset("legacy", {"name": "Sand Dune", "type": "texture",
                                                           "categories": ["sand"]}, keywords), 0)

    def test_categories_plural_are_scored_like_a_category(self):
        # The name carries no keyword at all: only `categories` can make this match.
        asset = {"name": "Rough Surface", "type": 1, "categories": ["gravel", "outdoor", "road"]}
        self.assertGreater(populate.score_asset("x", asset, populate.KEYWORDS["gravel"]), 0)
        self.assertEqual(0, populate.score_asset("x", {"name": "Rough Surface", "type": 1, "category": "indoor",
                                                       "categories": ["indoor"]}, populate.KEYWORDS["gravel"]))

    def test_jpg_is_preferred_over_png_and_exr_is_ignored(self):
        files_doc = {"Diffuse": live_polyhaven_map("sanddune", "diff")}
        chosen = populate.pick_1k_map(files_doc, ("Diffuse",))
        self.assertTrue(chosen["url"].endswith(".jpg"), chosen["url"])
        only_png = {"Diffuse": {"1k": {"png": {"size": 5, "url": "https://dl.polyhaven.org/x_1k.png"}}}}
        self.assertTrue(populate.pick_1k_map(only_png, ("Diffuse",))["url"].endswith(".png"))
        only_exr = {"Diffuse": {"1k": {"exr": {"size": 5, "url": "https://dl.polyhaven.org/x_1k.exr"}}}}
        self.assertIsNone(populate.pick_1k_map(only_exr, ("Diffuse",)), "exr is a working format, not albedo")

    def test_a_byte_size_is_not_mistaken_for_a_pixel_width(self):
        # 952,076 bytes is a normal 1K JPEG. Read as pixels it would look like a 952076 px map…
        files_doc = {"Diffuse": live_polyhaven_map("sanddune", "diff", byte_size=952076)}
        chosen = populate.pick_1k_map(files_doc, ("Diffuse",))
        self.assertIsNotNone(chosen)
        self.assertNotIn(952076, (chosen["width"], chosen["height"]))

    def test_an_explicit_oversized_dimension_is_still_refused(self):
        files_doc = {"Diffuse": {"1k": {"jpg": {"size": 1000, "width": 4096, "height": 4096,
                                                "url": "https://dl.polyhaven.org/4k_1k.jpg"}}}}
        with self.assertRaises(populate.PopulateError_):
            populate.pick_1k_map(files_doc, ("Diffuse",))

    def test_the_author_dict_becomes_a_plain_name(self):
        plan = populate.build_entries(self.documents, self.ids)
        self.assertTrue(plan["entries"])
        for entry in plan["entries"]:
            self.assertEqual("Rob Tuytel", entry["author"])
            self.assertNotIn("{", entry["author"])

    def test_the_whole_plan_survives_the_live_schema(self):
        documents = self.load()
        plan = populate.build_entries(documents, self.ids)
        self.assertEqual([], plan["unmatched"])
        self.assertEqual(2 * len(self.ids), len(plan["entries"]))
        for entry in plan["entries"]:
            self.assertTrue(entry["url"].startswith("https://dl.polyhaven.org/"), entry["url"])
            self.assertTrue(entry["url"].endswith(".jpg"))
            self.assertNotIn("_exr", entry["url"])
            self.assertNotIn("nor_dx", entry["url"])
            self.assertEqual("CC0 1.0", entry["license"])

    def test_two_surfaces_do_not_share_one_asset_unless_they_must(self):
        # `dirt_trail` and `mud_wetland` both like "mud": the second one has to look further down the list.
        assets = {
            "muddy_ground": {"name": "Muddy Ground", "type": 1, "categories": ["mud", "ground", "dirt"]},
            "mud_wetland_only": {"name": "Swamp Mud", "type": 1, "categories": ["mud", "swamp", "marsh"]},
        }
        picks = populate.pick_assets(assets, ["dirt_trail", "mud_wetland"])
        self.assertEqual({"dirt_trail", "mud_wetland"}, set(picks))
        self.assertNotEqual(picks["dirt_trail"]["asset_id"], picks["mud_wetland"]["asset_id"])

    def test_a_transient_read_is_retried(self):
        catalogue = live_polyhaven_catalogue(self.ids)
        seen = []

        class Flaky(FakePolyHavenApi):
            def __call__(inner, request, timeout=30):
                url = getattr(request, "full_url", str(request))
                seen.append(url)
                if len(seen) == 1:
                    raise urllib.error.URLError("connection reset")
                return FakePolyHavenApi.__call__(inner, request, timeout)

        with mock.patch.object(populate.time, "sleep", lambda _seconds: None):
            with contextlib.redirect_stdout(io.StringIO()):
                documents = populate.load_live(opener=Flaky(catalogue), material_ids=self.ids)
        assets_calls = [url for url in seen if "assets?t=textures" in url]
        self.assertEqual(2, len(assets_calls), "the refused catalogue read is retried exactly once")
        self.assertEqual(len(self.ids), len([url for url in seen if "/files/" in url]))
        self.assertTrue(documents["assets"])


ROOT_MANIFEST = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))),
                             "Docs", "ASSET_MANIFEST.csv")


class OfflineApplyPipelineTests(unittest.TestCase):
    """The half of the one-tap workflow that has never run: fetch → pin → install → verify.

    The first live dispatch died before this code was ever reached, so it is exercised here against `file://`
    URLs and real JPEG headers, into a temp destination, and then handed to the shipping gate itself.
    """

    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="wd-apply-")
        self.source = os.path.join(self.tmp, "downloads")
        self.staging = os.path.join(self.tmp, "staging")
        self.destination = os.path.join(self.tmp, "Ground")
        self.manifest = os.path.join(self.tmp, "ASSET_MANIFEST.csv")
        with open(os.path.join(ROOT_MANIFEST), "r", encoding="utf-8") as handle:
            write(self.manifest, handle.read().encode("utf-8"))

    def entries(self):
        made = []
        for slot, kind in (("asphalt_broken_albedo", "diff"), ("asphalt_broken_normal", "nor_gl")):
            path = write(os.path.join(self.source, f"asphaltbroken_{kind}_1k.jpg"), jpeg_bytes(1024, 1024))
            made.append({
                "slot": slot,
                "url": "file://" + path,
                "packName": "Poly Haven · Asphalt Broken (CC0 1.0)",
                "author": "Rob Tuytel",
                "license": "CC0 1.0",
                "sha256": "",
                "enabled": True,
                "polyhavenAsset": "asphaltbroken",
                "resolution": "1k",
            })
        return made

    def test_fetch_pins_a_real_hash_and_install_satisfies_the_shipping_gate(self):
        entries = self.entries()
        with contextlib.redirect_stdout(io.StringIO()):
            pinned = populate.fetch_and_pin(entries, staging=self.staging)
        for entry in pinned:
            self.assertRegex(entry["sha256"], r"^[0-9a-f]{64}$")
        self.assertTrue(os.path.exists(os.path.join(self.staging, "asphalt_broken_albedo.jpg")))

        with contextlib.redirect_stdout(io.StringIO()):
            status = populate.apply_and_verify(pinned, destination=self.destination,
                                               manifest=self.manifest, staging=self.staging)
        self.assertEqual(0, status)
        self.assertTrue(os.path.exists(os.path.join(self.destination, "asphalt_broken_albedo.jpg")))

        # The real gate, over the real output. A `file://` run cannot satisfy its "exact download URL" rule —
        # which is the gate working as designed — so that is the *only* problem it may report…
        problems = gate.check(self.destination, self.manifest)
        self.assertEqual(2, len(problems), problems)  # one per installed file
        for problem in problems:
            self.assertIn("manifest source must be the exact download URL", problem)
        # …and once the https URL the live run would have recorded is in the row, nothing is left to complain
        # about: the 1024 px JPEG, the licence, the pinned hash and the provenance are all already right.
        with open(self.manifest, "r", encoding="utf-8", newline="") as handle:
            reader = csv.DictReader(handle)
            header = reader.fieldnames
            rows = [dict(row) for row in reader]
        for row in rows:
            row["source"] = row["source"].replace("file://" + os.path.join(self.source, ""), "https://dl.polyhaven.org/")
        with open(self.manifest, "w", encoding="utf-8", newline="") as handle:
            writer = csv.DictWriter(handle, fieldnames=header, lineterminator="\n")
            writer.writeheader()
            writer.writerows(rows)
        self.assertEqual([], gate.check(self.destination, self.manifest))
        with open(self.manifest, "r", encoding="utf-8", newline="") as handle:
            rows = {row["asset_id"]: row for row in csv.DictReader(handle)}
        row = rows["tex.asphalt_broken_normal"]
        self.assertEqual("Texture", row["kind"])
        self.assertEqual("CC0 1.0", row["license"])
        self.assertIn(pinned[1]["sha256"], row["provenance"])
        self.assertIn("Rob Tuytel", row["provenance"])

    def test_a_tampered_download_is_refused_before_it_reaches_assets(self):
        entries = self.entries()
        with contextlib.redirect_stdout(io.StringIO()):
            pinned = populate.fetch_and_pin(entries, staging=self.staging)
        # Someone swaps the normal map after its hash was pinned.
        write(os.path.join(self.source, "asphaltbroken_nor_gl_1k.jpg"), jpeg_bytes(1024, 1024) + b"\x00tampered")
        with self.assertRaises(fetcher.FetchError_):
            fetcher.fetch(pinned[1], staging=self.staging, accept_new=True)
        self.assertFalse(os.path.exists(os.path.join(self.destination, "asphalt_broken_normal.jpg")))
