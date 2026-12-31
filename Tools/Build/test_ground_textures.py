#!/usr/bin/env python3
"""Tests for the Phase G2 ground-texture gate and the owner-machine fetch helper.

Both are pure standard library, so everything here is synthetic: real PNG/JPEG headers built byte by byte,
and a ``file://`` URL standing in for the CC0 pack host this sandbox cannot reach.
"""

import csv
import hashlib
import json
import os
import struct
import sys
import tempfile
import unittest
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Build"))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Art"))

import check_ground_textures as gate  # noqa: E402
import fetch_cc0_textures as fetcher  # noqa: E402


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

    def test_the_repository_source_list_is_empty_and_g_honest(self):
        self.assertEqual([], fetcher.load_sources(), "no CC0 pack may be claimed before it is downloaded")
        with open(fetcher.SOURCES, "r", encoding="utf-8") as handle:
            data = json.load(handle)
        self.assertIn("_schema", data)
        self.assertEqual([], data["entries"])

    def test_the_gate_suite_runs_the_texture_check(self):
        with open(os.path.join(ROOT, "Tools", "Build", "run_all_checks.py"), "r", encoding="utf-8") as handle:
            source = handle.read()
        self.assertIn("check_ground_textures.py", source)


if __name__ == "__main__":
    unittest.main()
