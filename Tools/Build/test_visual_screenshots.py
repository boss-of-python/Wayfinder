#!/usr/bin/env python3
"""Unit tests for Tools/Build/compare_screenshots.py (LEVEL capture pairs).

Run with: python3 -m unittest discover -s Tools/Build -p test_visual_screenshots.py
Also discovered by Tools/Build/run_all_checks.py.
"""
import json
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import compare_screenshots as cs  # noqa: E402


def solid(width, height, rgba):
    return [bytes(rgba) * width for _ in range(height)]


class PngRoundTripTests(unittest.TestCase):
    def test_encode_decode_round_trip(self):
        rows = [bytes(range(16)), bytes(range(16, 32))]
        png = cs.encode_png_rgba(4, 2, rows)
        w, h, decoded = cs.decode_png_rgba(png)
        self.assertEqual((w, h), (4, 2))
        self.assertEqual(decoded, rows)

    def test_decode_rejects_non_png(self):
        with self.assertRaises(ValueError):
            cs.decode_png_rgba(b"not a png at all")

    def test_decode_filters_sub_up_average_paeth(self):
        # Hand-build a 3x3 RGBA image, filter each row differently by inverse
        # filtering in the test, then check the decoder reconstructs it.
        width, height, bpp = 3, 3, 4
        original = [
            bytes([10, 20, 30, 255, 40, 50, 60, 255, 70, 80, 90, 255]),
            bytes([15, 25, 35, 255, 45, 55, 65, 255, 75, 85, 95, 255]),
            bytes([200, 10, 5, 255, 3, 99, 40, 255, 123, 222, 1, 255]),
        ]
        raw = bytearray()
        prev = bytes(width * bpp)
        for y, row in enumerate(original):
            ftype = y  # 0=None row0 patched below, 1=Sub row1, 2=Up row2 ... use 0,1,4 via mapping
            ftype = [0, 1, 4][y % 3]
            filt = bytearray(len(row))
            for i in range(len(row)):
                left = row[i - bpp] if i >= bpp else 0
                up = prev[i]
                up_left = prev[i - bpp] if i >= bpp else 0
                if ftype == 0:
                    pred = 0
                elif ftype == 1:
                    pred = left
                elif ftype == 2:
                    pred = up
                else:  # Paeth
                    p = left + up - up_left
                    pa, pb, pc = abs(p - left), abs(p - up), abs(p - up_left)
                    pred = left if (pa <= pb and pa <= pc) else (up if pb <= pc else up_left)
                filt[i] = (row[i] - pred) & 0xFF
            raw.append(ftype)
            raw.extend(filt)
            prev = row
        header = cs.struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
        png = cs.PNG_SIGNATURE + cs._chunk(b"IHDR", header) + cs._chunk(b"IDAT", cs.zlib.compress(bytes(raw), 9)) + cs._chunk(b"IEND", b"")
        w, h, decoded = cs.decode_png_rgba(png)
        self.assertEqual((w, h), (width, height))
        self.assertEqual(decoded, original)


class CompareTests(unittest.TestCase):
    def test_identical_is_not_visible(self):
        rows = solid(8, 8, (10, 20, 30, 255))
        metrics = cs.compare_rgba(rows, rows, 8, 8)
        self.assertFalse(metrics["isVisiblyDifferent"])
        self.assertEqual(metrics["meanAbsoluteDifference"], 0.0)

    def test_full_change_is_visible(self):
        a = solid(8, 8, (0, 0, 0, 255))
        b = solid(8, 8, (255, 255, 255, 255))
        metrics = cs.compare_rgba(a, b, 8, 8)
        self.assertTrue(metrics["isVisiblyDifferent"])
        self.assertEqual(metrics["fractionPixelsChanged"], 1.0)

    def test_pair_validation_rules(self):
        ma = {"momentId": "m", "level": 0, "seed": 7, "gameplayFingerprint": "fp"}
        mb = {"momentId": "m", "level": 9, "seed": 7, "gameplayFingerprint": "fp"}
        self.assertEqual(cs.validate_pair(ma, mb), [])
        self.assertTrue(cs.validate_pair(ma, dict(mb, gameplayFingerprint="other")))
        self.assertTrue(cs.validate_pair(ma, dict(mb, seed=8)))
        self.assertTrue(cs.validate_pair(ma, dict(mb, level=0)))
        self.assertTrue(cs.validate_pair(ma, dict(mb, momentId="elsewhere")))

    def test_compare_files_end_to_end(self):
        with tempfile.TemporaryDirectory() as tmp:
            pa = os.path.join(tmp, "a.png")
            pb = os.path.join(tmp, "b.png")
            side = os.path.join(tmp, "side.png")
            with open(pa, "wb") as fh:
                fh.write(cs.encode_png_rgba(8, 8, solid(8, 8, (0, 0, 0, 255))))
            with open(pb, "wb") as fh:
                fh.write(cs.encode_png_rgba(8, 8, solid(8, 8, (255, 255, 255, 255))))
            ma = {"momentId": "m", "level": 0, "seed": 7, "gameplayFingerprint": "fp"}
            mb = {"momentId": "m", "level": 9, "seed": 7, "gameplayFingerprint": "fp"}
            result, code = cs.compare_files(pa, pb, ma, mb, side)
            self.assertEqual(code, 0)
            self.assertEqual(result["status"], "PASS")
            self.assertTrue(os.path.exists(side))
            with open(side, "rb") as fh:
                w, h, _ = cs.decode_png_rgba(fh.read())
            self.assertEqual((w, h), (17, 8))

            # Invalid pair (gameplay moved) must be rejected even though pixels differ.
            result, code = cs.compare_files(pa, pb, ma, dict(mb, gameplayFingerprint="moved"), None)
            self.assertEqual(code, 2)
            self.assertEqual(result["status"], "INVALID PAIR")

            # Identical frames with a valid pair: no visible difference.
            result, code = cs.compare_files(pa, pa, ma, mb, None)
            self.assertEqual(code, 3)
            self.assertEqual(result["status"], "NO VISIBLE DIFFERENCE")

    def test_manifest_json_round_trip(self):
        # The compare tool consumes the capture command's manifest shape.
        manifest = {"momentId": "physics-ground", "level": 9, "seed": 20261226,
                    "gameplayFingerprint": "0123abcdef", "pngPath": "physics-ground-level9.png",
                    "width": 1280, "height": 720}
        with tempfile.TemporaryDirectory() as tmp:
            path = os.path.join(tmp, "m.json")
            with open(path, "w", encoding="utf-8") as fh:
                json.dump(manifest, fh)
            loaded = cs.load_manifest(path)
        self.assertEqual(loaded["level"], 9)
        self.assertEqual(loaded["seed"], 20261226)


if __name__ == "__main__":
    unittest.main()
