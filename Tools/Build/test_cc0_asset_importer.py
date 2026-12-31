#!/usr/bin/env python3
"""Tests for the Phase G1 CC0 importer (Tools/Art/import_cc0_assets.py).

Everything here is standard library plus a synthetic mesh: no network, no blender, no CC0 pack.
"""

import csv
import json
import os
import re
import struct
import sys
import tempfile
import unittest

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "Tools", "Art"))

import import_cc0_assets as importer  # noqa: E402


CUBE_OBJ = """# a unit cube with uv + normals
v -0.5 0 0.5
v 0.5 0 0.5
v 0.5 1.0 -0.5
v -0.5 1.0 -0.5
vt 0 0
vt 1 0
vt 1 1
vt 0 1
vn 0 0 1
f 1/1/1 2/2/1 3/3/1
f 1/1/1 3/3/1 4/4/1
"""

QUAD_OBJ = """v 0 2 0
v 10 2 0
v 10 4 0
v 0 4 0
f 1 2 3 4
"""


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)
    return path


def build_glb(positions, indices, normals=None, node=None, extra_nodes=()):
    """Builds the smallest legal binary glTF: one mesh, one triangle, no materials.

    ``extra_nodes`` adds further nodes that reuse the same mesh, which is how a Kenney kit car looks
    from the importer's side: one ``body`` node plus four ``wheel-*`` nodes in a single .glb.
    """
    normals = normals or [(0.0, 0.0, 1.0)] * len(positions)
    pos_bytes = b"".join(struct.pack("<3f", *p) for p in positions)
    nrm_bytes = b"".join(struct.pack("<3f", *n) for n in normals)
    idx_bytes = b"".join(struct.pack("<H", i) for i in indices)
    while len(idx_bytes) % 4:
        idx_bytes += b"\x00"
    blob = pos_bytes + nrm_bytes + idx_bytes

    gltf = {
        "asset": {"version": "2.0"},
        "buffers": [{"byteLength": len(blob)}],
        "bufferViews": [
            {"buffer": 0, "byteOffset": 0, "byteLength": len(pos_bytes)},
            {"buffer": 0, "byteOffset": len(pos_bytes), "byteLength": len(nrm_bytes)},
            {"buffer": 0, "byteOffset": len(pos_bytes) + len(nrm_bytes), "byteLength": len(idx_bytes)},
        ],
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": len(positions), "type": "VEC3"},
            {"bufferView": 1, "componentType": 5126, "count": len(normals), "type": "VEC3"},
            {"bufferView": 2, "componentType": 5123, "count": len(indices), "type": "SCALAR"},
        ],
        "meshes": [{"primitives": [{
            "attributes": {"POSITION": 0, "NORMAL": 1},
            "indices": 2,
        }]}],
        "nodes": [dict({"mesh": 0}, **(node or {}))] + [dict({"mesh": 0}, **n) for n in extra_nodes],
        "scenes": [{"nodes": list(range(1 + len(extra_nodes)))}],
    }
    json_chunk = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
    while len(json_chunk) % 4:
        json_chunk += b" "
    bin_chunk = blob
    while len(bin_chunk) % 4:
        bin_chunk += b"\x00"
    total = 12 + 8 + len(json_chunk) + 8 + len(bin_chunk)
    out = struct.pack("<III", 0x46546C67, 2, total)
    out += struct.pack("<II", len(json_chunk), 0x4E4F534A) + json_chunk
    out += struct.pack("<II", len(bin_chunk), 0x004E4942) + bin_chunk
    return out


class ObjTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="wd-cc0-")

    def entry(self, **overrides):
        base = {
            "assetId": "veh.scout.s1.chassis",
            "license": "CC0 1.0",
            "sourceUrl": "https://example.invalid/pack/chassis.glb",
            "sourcePath": "vehicles/chassis.obj",
            "pivotMode": "ground_datum_y0",
            "destination": "Assets/StreamingAssets/Models/chassis.obj",
        }
        base.update(overrides)
        base["_stagingRoot"] = self.tmp
        return base

    # ------------------------------------------------------------------ reading and normalising

    def test_obj_is_triangulated_and_deduplicated(self):
        path = write(os.path.join(self.tmp, "quad.obj"), QUAD_OBJ)
        mesh = importer.read_obj(path)
        self.assertEqual(2, mesh.triangle_count, "a quad fans into two triangles")
        self.assertEqual(4, len(mesh.positions))

    def test_obj_vertex_budget_is_per_corner_not_per_position(self):
        path = write(os.path.join(self.tmp, "cube.obj"), CUBE_OBJ)
        mesh = importer.read_obj(path)
        self.assertEqual(2, mesh.triangle_count)
        self.assertEqual(4, len(mesh.positions))
        self.assertEqual(4, len(mesh.uvs))
        self.assertEqual(4, len(mesh.normals))

    def test_ground_datum_pivot_drops_the_mesh_onto_y0_and_centres_xz(self):
        path = write(os.path.join(self.tmp, "quad.obj"), QUAD_OBJ)
        mesh = importer.normalize(importer.read_obj(path), self.entry())
        lo, hi = mesh.bounds()
        self.assertAlmostEqual(0.0, lo[1], places=5)
        self.assertAlmostEqual(0.0, (lo[0] + hi[0]) * 0.5, places=5)
        self.assertAlmostEqual(0.0, (lo[2] + hi[2]) * 0.5, places=5)

    def test_axle_center_pivot_centres_every_axis(self):
        path = write(os.path.join(self.tmp, "quad.obj"), QUAD_OBJ)
        mesh = importer.normalize(importer.read_obj(path), self.entry(pivotMode="axle_center"))
        lo, hi = mesh.bounds()
        for axis in range(3):
            self.assertAlmostEqual(0.0, (lo[axis] + hi[axis]) * 0.5, places=5)

    def test_unknown_pivot_mode_is_rejected(self):
        path = write(os.path.join(self.tmp, "quad.obj"), QUAD_OBJ)
        with self.assertRaises(importer.ImportError_):
            importer.normalize(importer.read_obj(path), self.entry(pivotMode="centre_of_mass"))

    def test_target_extent_scales_without_stretching(self):
        path = write(os.path.join(self.tmp, "quad.obj"), QUAD_OBJ)
        entry = self.entry(targetExtentMeters=[2.0, 1.0, 0.0])
        mesh = importer.normalize(importer.read_obj(path), entry)
        lo, hi = mesh.bounds()
        # 10 x 2 x 0 quad fitted into a 2 x 1 x 0 box keeps its aspect (min ratio wins).
        self.assertAlmostEqual(2.0, hi[0] - lo[0], places=4)
        self.assertAlmostEqual(0.4, hi[1] - lo[1], places=4)

    def test_rotation_is_applied_to_positions_and_normals(self):
        path = write(os.path.join(self.tmp, "cube.obj"), CUBE_OBJ)
        straight = importer.read_obj(path)
        turned = importer.normalize(importer.read_obj(path), self.entry(rotateDeg=[0, 180, 0]))
        self.assertAlmostEqual(-straight.positions[0][0], turned.positions[0][0], places=5)
        self.assertAlmostEqual(straight.positions[0][2] * -1, turned.positions[0][2], places=5)
        self.assertAlmostEqual(straight.normals[0][2] * -1, turned.normals[0][2], places=5)

    def test_output_is_byte_identical_across_runs(self):
        source = write(os.path.join(self.tmp, "cube.obj"), CUBE_OBJ)
        first = os.path.join(self.tmp, "a.obj")
        second = os.path.join(self.tmp, "b.obj")
        importer.write_obj(importer.normalize(importer.read_obj(source), self.entry()), first)
        importer.write_obj(importer.normalize(importer.read_obj(source), self.entry()), second)
        with open(first, "rb") as handle:
            left = handle.read()
        with open(second, "rb") as handle:
            right = handle.read()
        self.assertEqual(left, right)
        self.assertEqual(importer.sha256_of(first), importer.sha256_of(second))
        self.assertTrue(left.decode("ascii").isascii())

    def test_written_obj_reparses_to_the_same_triangle_count(self):
        source = write(os.path.join(self.tmp, "cube.obj"), CUBE_OBJ)
        mesh = importer.normalize(importer.read_obj(source), self.entry())
        out = os.path.join(self.tmp, "out.obj")
        importer.write_obj(mesh, out)
        again = importer.read_obj(out)
        self.assertEqual(mesh.triangle_count, again.triangle_count)
        self.assertEqual(len(mesh.positions), len(again.positions))

    # ------------------------------------------------------------------------------ glb support

    def test_binary_glb_is_read_and_normalised(self):
        blob = build_glb([(0.0, 3.0, 0.0), (2.0, 3.0, 0.0), (0.0, 5.0, 0.0)], [0, 1, 2])
        path = os.path.join(self.tmp, "tri.glb")
        with open(path, "wb") as handle:
            handle.write(blob)
        mesh = importer.normalize(importer.read_mesh(path), self.entry())
        self.assertEqual(1, mesh.triangle_count)
        self.assertEqual(3, len(mesh.positions))
        lo, hi = mesh.bounds()
        self.assertAlmostEqual(0.0, lo[1], places=5, msg="the glb goes through the same pivot rule")

    def test_glb_node_transform_is_applied(self):
        blob = build_glb([(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0)], [0, 1, 2],
                         node={"translation": [0.0, 100.0, 0.0]})
        path = os.path.join(self.tmp, "moved.glb")
        with open(path, "wb") as handle:
            handle.write(blob)
        mesh = importer.read_mesh(path)
        self.assertAlmostEqual(100.0, min(p[1] for p in mesh.positions), places=4)

    def _multi_node_glb(self):
        blob = build_glb(
            [(0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0)], [0, 1, 2],
            node={"name": "body"},
            extra_nodes=[{"name": "wheel-front", "translation": [0.0, 100.0, 0.0]},
                         {"name": "wheel-rear", "translation": [0.0, 200.0, 0.0]}])
        path = os.path.join(self.tmp, "car.glb")
        with open(path, "wb") as handle:
            handle.write(blob)
        return path

    def test_glb_node_name_filter_keeps_only_the_named_node(self):
        path = self._multi_node_glb()
        body = importer.read_mesh(path, "body")
        self.assertEqual(3, len(body.positions), "the chassis filter must drop the three wheel nodes")
        self.assertAlmostEqual(1.0, max(p[1] for p in body.positions), places=4)

        wheels = importer.read_mesh(path, ["wheel-front", "wheel-rear"])
        self.assertEqual(6, len(wheels.positions))
        self.assertAlmostEqual(201.0, max(p[1] for p in wheels.positions), places=4)

        both = importer.read_mesh(path, ["body", "wheel-front"])
        self.assertEqual(6, len(both.positions), "a list filter keeps every named node")

    def test_glb_node_name_filter_names_the_available_meshes(self):
        path = self._multi_node_glb()
        with self.assertRaises(importer.ImportError_) as caught:
            importer.read_mesh(path, "chassis")
        message = str(caught.exception)
        self.assertIn("chassis", message)
        self.assertIn("body", message, "the error must list what the file actually has")
        self.assertIn("wheel-front", message)

    def test_glb_node_name_filter_rejects_an_empty_or_wrongly_typed_filter(self):
        path = self._multi_node_glb()
        for bad in ([], ["body", ""], 7, {"body": True}):
            with self.assertRaises(importer.ImportError_):
                importer.read_mesh(path, bad)

    def test_obj_cannot_take_a_node_name_filter(self):
        path = write(os.path.join(self.tmp, "quad.obj"), QUAD_OBJ)
        with self.assertRaises(importer.ImportError_) as caught:
            importer.read_mesh(path, "body")
        self.assertIn("glb", str(caught.exception).lower())

    def test_validate_entry_checks_the_node_name_shape(self):
        importer.validate_entry(self.entry(nodeName="body", sourcePath="car.glb"),
                                {"veh.scout.s1.chassis"})
        importer.validate_entry(self.entry(nodeName=["body", "wheels"], sourcePath="car.glb"),
                                {"veh.scout.s1.chassis"})
        for bad in ([], "", "   ", 7, ["body", 3]):
            with self.assertRaises(importer.ImportError_):
                importer.validate_entry(self.entry(nodeName=bad, sourcePath="car.glb"),
                                        {"veh.scout.s1.chassis"})
        with self.assertRaises(importer.ImportError_) as caught:
            importer.validate_entry(self.entry(nodeName="body", sourcePath="vehicles/chassis.obj"),
                                    {"veh.scout.s1.chassis"})
        self.assertIn(".glb", str(caught.exception))

    def test_glb_rejects_a_non_container(self):
        path = write(os.path.join(self.tmp, "fake.glb"), "not a glb at all")
        with self.assertRaises(importer.ImportError_):
            importer.read_glb(path)

    def test_unsupported_extension_is_rejected(self):
        path = write(os.path.join(self.tmp, "model.fbx"), "whatever")
        with self.assertRaises(importer.ImportError_):
            importer.read_mesh(path)

    # ------------------------------------------------------------------------ validation gates

    def test_cc_by_license_is_rejected(self):
        entry = self.entry(license="CC-BY 4.0")
        with self.assertRaises(importer.ImportError_) as caught:
            importer.validate_entry(entry, None)
        self.assertIn("CC0 1.0", str(caught.exception))

    def test_missing_license_is_rejected(self):
        entry = self.entry()
        entry.pop("license")
        with self.assertRaises(importer.ImportError_):
            importer.validate_entry(entry, None)

    def test_source_url_must_be_absolute(self):
        with self.assertRaises(importer.ImportError_):
            importer.validate_entry(self.entry(sourceUrl="some-pack.zip"), None)

    def test_triangle_budget_is_enforced(self):
        write(os.path.join(self.tmp, "vehicles/chassis.obj"), QUAD_OBJ)
        entry = self.entry(sourcePath="vehicles/chassis.obj", maxTrianglesLod0=1)
        with self.assertRaises(importer.ImportError_) as caught:
            importer.prepare(entry, None, staging=self.tmp)
        self.assertIn("budget", str(caught.exception))

    def test_triangle_budget_accepts_a_mesh_inside_it(self):
        write(os.path.join(self.tmp, "vehicles/chassis.obj"), QUAD_OBJ)
        entry = self.entry(sourcePath="vehicles/chassis.obj", maxTrianglesLod0=8)
        _, mesh, destination = importer.prepare(entry, None, staging=self.tmp)
        self.assertEqual(2, mesh.triangle_count)
        self.assertTrue(destination.endswith("chassis.obj"))

    def test_texture_cap_rejects_above_1024(self):
        with self.assertRaises(importer.ImportError_):
            importer.validate_entry(self.entry(textureMaxPixels=2048), None)
        self.assertEqual("veh.scout.s1.chassis",
                         importer.validate_entry(self.entry(textureMaxPixels=1024), None))

    def test_missing_staged_source_is_reported(self):
        with self.assertRaises(importer.ImportError_) as caught:
            importer.prepare(self.entry(sourcePath="vehicles/absent.glb"), None, staging=self.tmp)
        self.assertIn("not found", str(caught.exception))

    def test_unknown_asset_id_is_reported(self):
        with self.assertRaises(importer.ImportError_) as caught:
            importer.validate_entry(self.entry(), {"veh.other"})
        self.assertIn("streaming_assets.json", str(caught.exception))

    # ------------------------------------------------------------------------- mapping and runs

    def test_disabled_entries_are_skipped(self):
        mapping = os.path.join(self.tmp, "map.json")
        write(mapping, json.dumps({"entries": [
            {"assetId": "a", "enabled": False, "sourcePath": "nope.glb"},
            {"assetId": "b", "enabled": False, "sourcePath": "nope2.glb"},
        ]}))
        self.assertEqual([], importer.load_map(mapping, staging=self.tmp))

    def test_disabled_entries_do_not_fail_a_dry_run(self):
        mapping = os.path.join(self.tmp, "map.json")
        write(mapping, json.dumps({"entries": [{"assetId": "a", "enabled": False}]}))
        report = importer.run(apply=False, map_path=mapping, streaming_json=os.path.join(self.tmp, "none.json"),
                              manifest=os.path.join(self.tmp, "M.csv"), staging=self.tmp)
        self.assertEqual([], report["errors"])
        self.assertEqual([], report["validated"])

    def test_repository_map_is_fully_imported_and_clean(self):
        """Phase M5: the map ships enabled entries, and the committed output satisfies every one.

        CI has no staging directory and no network, so a dry run must validate the *committed* state:
        the asset id, the source URL, the pack name and the SHA-256 on disk all have to agree.
        """
        mapping = importer.load_map(importer.DEFAULT_MAP)
        self.assertEqual(41, len(mapping),
                         "Phase M5 imported 3 structures in Batch 1, 26 meshes in Batch 2 and 12 "
                         "structures and props in Batch 3")
        asset_ids = {entry["assetId"] for entry in mapping}
        for batch1 in ("env.hub.outpost_garage", "env.forest.ranger_cabin", "env.highlands.alpine_shelter"):
            self.assertIn(batch1, asset_ids)
        # Batch 2: four distinct chassis, four distinct wheels and a wide slice of world props.
        for vehicle in ("scout.s1", "mule.m2", "lynx.l3", "atlas.a4"):
            self.assertIn(f"veh.{vehicle}.chassis", asset_ids)
            self.assertIn(f"veh.{vehicle}.wheel", asset_ids)
        # Batch 3: the world-only props and structures that finally had an honest CC0 match.
        for batch3 in ("env.landmark.watchtower", "env.forest.timber_dock",
                       "env.wetlands.raised_boardwalk", "env.wetlands.sluice_gate",
                       "env.city.highway_gantry", "env.city.collapsed_billboard",
                       "env.city.concrete_barrier", "env.prop.fuel_depot_tank",
                       "env.prop.cargo_pallet_stack", "env.prop.salvage_cache",
                       "env.hub.field_camp", "env.tree.forest_deadwood"):
            self.assertIn(batch3, asset_ids, "Batch 3 must import the structures it can license")
        # Every biome needs its own scatter silhouettes, not one tree reused five times.
        for scatter in ("env.tree.forest_pine", "env.tree.forest_birch", "env.tree.wetland_cypress",
                        "env.tree.highland_larch", "env.tree.snow_pine", "env.rock.granite_outcrop",
                        "env.rock.mossy_cluster", "env.rock.canyon_hoodoo",
                        "env.rock.basalt_column_cluster", "env.canyon.mesa_spire"):
            self.assertIn(scatter, asset_ids, "the batch must add biome scatter silhouettes")

        sources = [entry["sourceUrl"] for entry in mapping]
        self.assertEqual(len(sources), len(set(sources)), "no two assets may share one source mesh")
        chassis_sources = {entry["sourceUrl"] for entry in mapping if entry["assetId"].endswith(".chassis")}
        self.assertEqual(4, len(chassis_sources), "each rig needs its own chassis mesh")

        for entry in mapping:
            self.assertEqual("CC0 1.0", entry["license"])
            self.assertTrue(
                entry["sourceUrl"].startswith("https://github.com/KenneyNL/")
                or entry["sourceUrl"].startswith("https://github.com/shorepine/kenney/blob/"),
                f"{entry['assetId']}: the source must be a pinned github.com URL")
            self.assertIn("CC0", entry["packName"])

        report = importer.run(apply=False)
        self.assertEqual([], report["errors"])
        self.assertEqual([], report["applied"])
        self.assertEqual(sorted(entry["assetId"] for entry in mapping), sorted(report["validated"]))

    def test_invalid_entry_reports_an_error_without_raising(self):
        mapping = os.path.join(self.tmp, "map.json")
        write(mapping, json.dumps({"entries": [self.entry(license="CC-BY-SA 3.0")]}))
        report = importer.run(apply=False, map_path=mapping,
                              streaming_json=os.path.join(self.tmp, "none.json"),
                              manifest=os.path.join(self.tmp, "M.csv"), staging=self.tmp)
        self.assertEqual(1, len(report["errors"]))
        self.assertIn("rejected", report["errors"][0])

    # --------------------------------------------------------------------- apply and round-trip

    def _apply_setup(self):
        write(os.path.join(self.tmp, "vehicles/chassis.obj"), QUAD_OBJ)
        streaming = os.path.join(self.tmp, "streaming.json")
        write(streaming, json.dumps([{
            "id": "veh.scout.s1.chassis", "name": "Chassis", "category": "vehicle",
            "relativePath": "Models/scout_s1_chassis.obj", "format": "obj", "required": True,
            "pivotConvention": "ground_datum_y0", "vertexCount": 0, "uvCount": 0, "normalCount": 0,
            "triangleCount": 0, "maxTrianglesLod0": 45000, "boundsMin": [0, 0, 0],
            "boundsMax": [0, 0, 0], "sha256": "", "license": "placeholder",
            "generator": "old",
        }, {
            "id": "veh.scout.s1.wheel", "relativePath": "Models/wheel.obj", "sha256": "keep-me",
        }], indent=2))
        manifest = os.path.join(self.tmp, "ASSET_MANIFEST.csv")
        mapping = os.path.join(self.tmp, "map.json")
        entry = self.entry(sourcePath="vehicles/chassis.obj",
                           destination=os.path.join(self.tmp, "StreamingAssets/Models/scout_s1_chassis.obj"),
                           maxTrianglesLod0=16, packName="Example CC0 Pack")
        write(mapping, json.dumps({"entries": [entry]}))
        return streaming, manifest, mapping

    def test_apply_writes_the_mesh_and_updates_the_metadata(self):
        streaming, manifest, mapping = self._apply_setup()
        report = importer.run(apply=True, map_path=mapping, streaming_json=streaming,
                              manifest=manifest, staging=self.tmp)
        self.assertEqual([], report["errors"])
        self.assertEqual(["veh.scout.s1.chassis"], report["applied"])

        written = os.path.join(self.tmp, "StreamingAssets/Models/scout_s1_chassis.obj")
        self.assertTrue(os.path.exists(written))

        with open(streaming, "r", encoding="utf-8") as handle:
            rows = {row["id"]: row for row in json.load(handle)}
        row = rows["veh.scout.s1.chassis"]
        self.assertEqual(importer.sha256_of(written), row["sha256"])
        self.assertEqual(2, row["triangleCount"])
        self.assertEqual(4, row["vertexCount"])
        self.assertEqual("CC0 1.0", row["license"])
        self.assertEqual("Tools/Art/import_cc0_assets.py", row["generator"])
        self.assertEqual("keep-me", rows["veh.scout.s1.wheel"]["sha256"], "untouched rows survive")

        with open(manifest, "r", encoding="utf-8", newline="") as handle:
            import csv as _csv
            manifest_rows = list(_csv.DictReader(handle))
        self.assertEqual(1, len(manifest_rows))
        self.assertEqual("veh.scout.s1.chassis", manifest_rows[0]["asset_id"])
        self.assertEqual("CC0 1.0", manifest_rows[0]["license"])
        self.assertIn(importer.sha256_of(written), manifest_rows[0]["provenance"])
        self.assertIn("Example CC0 Pack", manifest_rows[0]["provenance"])

    def test_apply_is_idempotent(self):
        streaming, manifest, mapping = self._apply_setup()
        importer.run(apply=True, map_path=mapping, streaming_json=streaming, manifest=manifest,
                     staging=self.tmp)
        first = importer.sha256_of(streaming), importer.sha256_of(manifest)
        importer.run(apply=True, map_path=mapping, streaming_json=streaming, manifest=manifest,
                     staging=self.tmp)
        second = importer.sha256_of(streaming), importer.sha256_of(manifest)
        self.assertEqual(first, second, "re-importing the same source must not churn the files")

    def test_dry_run_writes_nothing(self):
        streaming, manifest, mapping = self._apply_setup()
        before = importer.sha256_of(streaming)
        report = importer.run(apply=False, map_path=mapping, streaming_json=streaming,
                              manifest=manifest, staging=self.tmp)
        self.assertEqual(1, len(report["validated"]))
        self.assertEqual([], report["applied"])
        self.assertFalse(os.path.exists(os.path.join(self.tmp, "StreamingAssets/Models/scout_s1_chassis.obj")))
        self.assertFalse(os.path.exists(manifest))
        self.assertEqual(before, importer.sha256_of(streaming))

    def test_check_manifest_accepts_the_repository_manifest(self):
        self.assertEqual([], importer.check_manifest())
        self.assertEqual([], importer.verify_manifest_hashes(importer.DEFAULT_MANIFEST,
                                                             importer.DEFAULT_STREAMING_JSON))

    def test_check_manifest_enforces_the_cc0_rules(self):
        good_url = "https://example.invalid/pack/wheel.glb"
        digest = "a" * 64
        cases = [
            (f"x,Model,d,{good_url},CC0 1.0,p sha256 {digest},Imported,", []),
            (f"x,Model,d,{good_url},CC0 1.0,no hash here,Imported,", ["SHA-256"]),
            ("x,Model,d,ThirdParty_Staging/wheel.glb,CC0 1.0,p sha256 " + digest + ",Imported,", ["download URL"]),
            (f"x,Model,d,{good_url},CC-BY 4.0,p sha256 {digest},Imported,", ["rejected", "CC0 1.0"]),
            (f"x,Model,d,{good_url},GPL-3.0,p sha256 {digest},Imported,", ["rejected"]),
            (f"x,Model,d,{good_url},,p sha256 {digest},Imported,", ["no license"]),
        ]
        for row, expected in cases:
            manifest = os.path.join(self.tmp, "M.csv")
            write(manifest, "asset_id,kind,description,source,license,provenance,status,notes\n" + row + "\n")
            problems = importer.check_manifest(manifest)
            for needle in expected:
                self.assertTrue(any(needle in problem for problem in problems),
                                f"expected '{needle}' in {problems}")
            if not expected:
                self.assertEqual([], problems)

    def test_the_gate_suite_runs_the_manifest_check(self):
        # The importer is only a legal safeguard if CI actually executes it.
        checks = os.path.join(ROOT, "Tools", "Build", "run_all_checks.py")
        with open(checks, "r", encoding="utf-8") as handle:
            source = handle.read()
        self.assertIn("import_cc0_assets.py", source)
        self.assertIn("--check-manifest", source)

    def test_check_manifest_flags_a_missing_license(self):
        manifest = os.path.join(self.tmp, "M.csv")
        write(manifest, "asset_id,kind,description,source,license,provenance,status,notes\n"
                        "x,Model,d,https://example.invalid/x.glb,,p,s,\n")
        self.assertTrue(importer.check_manifest(manifest))

    def test_sha_mismatch_is_detected(self):
        streaming, manifest, mapping = self._apply_setup()
        importer.run(apply=True, map_path=mapping, streaming_json=streaming, manifest=manifest,
                     staging=self.tmp)
        written = os.path.join(self.tmp, "StreamingAssets/Models/scout_s1_chassis.obj")
        with open(written, "a", encoding="ascii") as handle:
            handle.write("# tampered\n")
        problems = importer.verify_manifest_hashes(
            manifest, streaming, assets_root=os.path.join(self.tmp, "StreamingAssets"))
        self.assertTrue(any("sha256" in problem for problem in problems))


if __name__ == "__main__":
    unittest.main()


# ----------------------------------------------------------------------------------------------- audio


def ogg_page(payload, granule=0, header_type=0, sequence=0):
    """Builds one legal Ogg page (no CRC verification: the importer reads headers only)."""
    segments = []
    remaining = len(payload)
    while remaining >= 255:
        segments.append(255)
        remaining -= 255
    segments.append(remaining)
    header = (b"OggS" + bytes([0, header_type]) + struct.pack("<q", granule)
              + struct.pack("<I", 1) + struct.pack("<I", sequence)
              + b"\x00\x00\x00\x00" + bytes([len(segments)]) + bytes(segments))
    return header + payload


def vorbis_id_packet(sample_rate=44100, channels=2):
    return (b"\x01vorbis" + struct.pack("<I", 0) + bytes([channels]) + struct.pack("<I", sample_rate)
            + struct.pack("<i", -1) + struct.pack("<i", 128000) + struct.pack("<i", -1)
            + bytes([0xB8]) + b"\x01")


def opus_id_packet(channels=2, sample_rate=48000):
    return (b"OpusHead" + bytes([1, channels]) + struct.pack("<H", 312) + struct.pack("<I", sample_rate)
            + struct.pack("<h", 0) + bytes([0]))


def build_ogg(seconds=1.0, sample_rate=44100, channels=2, opus=False):
    frames = int(seconds * sample_rate)
    head = opus_id_packet(channels) if opus else vorbis_id_packet(sample_rate, channels)
    return (ogg_page(head, granule=0, header_type=0x02, sequence=0)
            + ogg_page(b"\x00" * 8, granule=frames, header_type=0x04, sequence=1))


def build_wav(seconds=1.0, sample_rate=22050, channels=1):
    import io
    import wave as wave_module
    buffer = io.BytesIO()
    with wave_module.open(buffer, "wb") as handle:
        handle.setnchannels(channels)
        handle.setsampwidth(2)
        handle.setframerate(sample_rate)
        handle.writeframes(b"\x00\x00" * int(seconds * sample_rate) * channels)
    return buffer.getvalue()


class AudioTests(unittest.TestCase):
    """Phase M5: the CC0 audio half of the importer (Resources/Audio/README.txt is the contract)."""

    def setUp(self):
        self.tmp = tempfile.mkdtemp(prefix="wd-cc0-audio-")
        self.audio_dir = os.path.join(self.tmp, "Audio")
        os.makedirs(self.audio_dir, exist_ok=True)
        self.manifest = os.path.join(self.tmp, "ASSET_MANIFEST.csv")

    def entry(self, **overrides):
        base = {
            "slot": "ui_click",
            "license": "CC0 1.0",
            "sourceUrl": "https://example.invalid/pack/click.ogg",
            "sourcePath": "pack/click.ogg",
            "packName": "Example · Pack (assets CC0 1.0)",
            "loop": False,
            "description": "Generic button tap",
        }
        base.update(overrides)
        base["_stagingRoot"] = self.tmp
        return base

    def stage(self, payload, relative="pack/click.ogg"):
        path = os.path.join(self.tmp, relative)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "wb") as handle:
            handle.write(payload)
        return path

    def mapping(self, *entries):
        path = os.path.join(self.tmp, "map.json")
        write(path, json.dumps({"entries": [], "audio": list(entries)}))
        return path

    # ------------------------------------------------------------------------------- header reading

    def test_vorbis_header_reports_rate_channels_and_duration(self):
        path = self.stage(build_ogg(seconds=7.5, sample_rate=44100, channels=2))
        info = importer.read_audio_info(path)
        self.assertEqual("vorbis", info["codec"])
        self.assertEqual(44100, info["sample_rate"])
        self.assertEqual(2, info["channels"])
        self.assertAlmostEqual(7.5, info["duration"], places=2)

    def test_opus_header_uses_its_48khz_granule_clock(self):
        path = self.stage(build_ogg(seconds=3.0, sample_rate=48000, opus=True))
        info = importer.read_audio_info(path)
        self.assertEqual("opus", info["codec"])
        self.assertEqual(48000, info["sample_rate"])
        self.assertAlmostEqual(3.0, info["duration"], places=2)

    def test_wav_header_is_read_with_the_standard_library(self):
        path = self.stage(build_wav(seconds=0.5), "pack/click.wav")
        info = importer.read_audio_info(path)
        self.assertEqual("pcm", info["codec"])
        self.assertEqual(22050, info["sample_rate"])
        self.assertEqual(1, info["channels"])
        self.assertAlmostEqual(0.5, info["duration"], places=2)

    def test_a_non_ogg_file_is_rejected(self):
        path = self.stage(b"not an ogg stream at all, just text padding to length")
        with self.assertRaises(importer.ImportError_):
            importer.read_audio_info(path)

    # ------------------------------------------------------------------------------------ validation

    def test_unknown_slot_is_rejected(self):
        with self.assertRaises(importer.ImportError_) as caught:
            importer.validate_audio_entry(self.entry(slot="menu_blip"))
        self.assertIn("not one of the 17 slots", str(caught.exception))

    def test_cc_by_audio_is_rejected(self):
        with self.assertRaises(importer.ImportError_) as caught:
            importer.validate_audio_entry(self.entry(license="CC-BY 4.0"))
        self.assertIn("rejected", str(caught.exception))

    def test_audio_source_url_must_be_absolute(self):
        with self.assertRaises(importer.ImportError_):
            importer.validate_audio_entry(self.entry(sourceUrl="packs/click.ogg"))

    def test_only_ogg_or_wav_is_accepted(self):
        with self.assertRaises(importer.ImportError_):
            importer.validate_audio_entry(self.entry(sourcePath="pack/click.mp3"))

    def test_one_shot_outside_the_two_second_window_is_rejected(self):
        self.stage(build_ogg(seconds=5.0))
        with self.assertRaises(importer.ImportError_) as caught:
            importer.prepare_audio(self.entry(), staging=self.tmp, audio_dir=self.audio_dir)
        self.assertIn("one-shot window", str(caught.exception))

    def test_a_marked_loop_uses_the_loop_window(self):
        self.stage(build_ogg(seconds=6.0))
        entry = self.entry(slot="engine_idle", loop=True)
        prepared, info, _ = importer.prepare_audio(entry, staging=self.tmp, audio_dir=self.audio_dir)
        self.assertAlmostEqual(6.0, info["duration"], places=2)
        self.assertEqual("engine_idle", prepared["slot"])

    def test_a_loop_longer_than_thirty_seconds_is_rejected(self):
        self.stage(build_ogg(seconds=45.0))
        with self.assertRaises(importer.ImportError_):
            importer.prepare_audio(self.entry(slot="engine_idle", loop=True), staging=self.tmp,
                                   audio_dir=self.audio_dir)

    def test_ambience_must_be_stereo(self):
        self.stage(build_ogg(seconds=12.0, channels=1))
        with self.assertRaises(importer.ImportError_) as caught:
            importer.prepare_audio(self.entry(slot="ambient_city", loop=True), staging=self.tmp,
                                   audio_dir=self.audio_dir)
        self.assertIn("stereo", str(caught.exception))

    def test_missing_staged_clip_is_reported(self):
        report = importer.run(apply=False, map_path=self.mapping(self.entry()),
                              streaming_json=os.path.join(self.tmp, "none.json"),
                              manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        self.assertEqual(1, len(report["errors"]))
        self.assertIn("staged source not found", report["errors"][0])

    # ---------------------------------------------------------------------------------- importing

    def test_apply_copies_the_clip_and_writes_a_cc0_manifest_row(self):
        payload = build_ogg(seconds=0.2)
        self.stage(payload)
        report = importer.run(apply=True, map_path=self.mapping(self.entry()),
                              streaming_json=os.path.join(self.tmp, "none.json"),
                              manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        self.assertEqual([], report["errors"])
        self.assertEqual(["ui_click"], report["audioApplied"])

        shipped = os.path.join(self.audio_dir, "ui_click.ogg")
        self.assertTrue(os.path.exists(shipped), "the clip is copied under its slot name")
        with open(shipped, "rb") as handle:
            self.assertEqual(payload, handle.read(), "bytes are copied verbatim, no re-encode")

        with open(self.manifest, newline="", encoding="utf-8") as handle:
            rows = {row["asset_id"]: row for row in csv.DictReader(handle)}
        row = rows["audio.ui_click"]
        self.assertEqual("Audio Clip", row["kind"])
        self.assertEqual("CC0 1.0", row["license"])
        self.assertEqual(self.entry()["sourceUrl"], row["source"])
        self.assertIn(importer.sha256_of(shipped), row["provenance"])
        self.assertTrue(row["notes"].endswith("Audio/ui_click.ogg"),
                        "the notes column names the shipped clip, not the staging path")

        self.assertEqual([], importer.check_audio(self.manifest, self.audio_dir))

    def test_a_dry_run_writes_no_clip(self):
        self.stage(build_ogg(seconds=0.2))
        report = importer.run(apply=False, map_path=self.mapping(self.entry()),
                              streaming_json=os.path.join(self.tmp, "none.json"),
                              manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        self.assertEqual([], report["errors"])
        self.assertEqual(["ui_click"], report["audioValidated"])
        self.assertEqual([], report["audioApplied"])
        self.assertEqual([], os.listdir(self.audio_dir))
        self.assertFalse(os.path.exists(self.manifest))

    def test_committed_state_satisfies_a_dry_run_without_the_pack(self):
        self.stage(build_ogg(seconds=0.2))
        importer.run(apply=True, map_path=self.mapping(self.entry()),
                     streaming_json=os.path.join(self.tmp, "none.json"),
                     manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        os.remove(os.path.join(self.tmp, "pack/click.ogg"))          # the pack is gone, as in CI

        report = importer.run(apply=False, map_path=self.mapping(self.entry()),
                              streaming_json=os.path.join(self.tmp, "none.json"),
                              manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        self.assertEqual([], report["errors"])
        self.assertEqual(["ui_click"], report["audioSatisfied"])

    def test_a_changed_manifest_url_breaks_the_satisfied_state(self):
        self.stage(build_ogg(seconds=0.2))
        importer.run(apply=True, map_path=self.mapping(self.entry()),
                     streaming_json=os.path.join(self.tmp, "none.json"),
                     manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        os.remove(os.path.join(self.tmp, "pack/click.ogg"))

        moved = self.entry(sourceUrl="https://example.invalid/other/click.ogg")
        report = importer.run(apply=False, map_path=self.mapping(moved),
                              streaming_json=os.path.join(self.tmp, "none.json"),
                              manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        self.assertEqual(1, len(report["errors"]), "a different source URL is a different claim")

    def test_a_stale_clip_with_the_other_extension_is_removed(self):
        with open(os.path.join(self.audio_dir, "ui_click.wav"), "wb") as handle:
            handle.write(build_wav(seconds=0.2))
        self.stage(build_ogg(seconds=0.2))
        importer.run(apply=True, map_path=self.mapping(self.entry()),
                     streaming_json=os.path.join(self.tmp, "none.json"),
                     manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        self.assertFalse(os.path.exists(os.path.join(self.audio_dir, "ui_click.wav")),
                         "one file per slot, or Resources.Load becomes ambiguous")

    # -------------------------------------------------------------------------------------- checks

    def test_check_audio_flags_a_clip_without_a_manifest_row(self):
        self.stage(build_ogg(seconds=0.2))
        importer.run(apply=True, map_path=self.mapping(self.entry()),
                     streaming_json=os.path.join(self.tmp, "none.json"),
                     manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        os.remove(self.manifest)
        problems = importer.check_audio(self.manifest, self.audio_dir)
        self.assertTrue(any("no ASSET_MANIFEST.csv row" in problem for problem in problems))

    def test_check_audio_flags_a_hash_mismatch(self):
        self.stage(build_ogg(seconds=0.2))
        importer.run(apply=True, map_path=self.mapping(self.entry()),
                     streaming_json=os.path.join(self.tmp, "none.json"),
                     manifest=self.manifest, staging=self.tmp, audio_dir=self.audio_dir)
        with open(os.path.join(self.audio_dir, "ui_click.ogg"), "ab") as handle:
            handle.write(b"\x00")
        problems = importer.check_audio(self.manifest, self.audio_dir)
        self.assertTrue(any("does not match the manifest row" in problem for problem in problems))

    def test_check_audio_flags_an_unknown_slot_file(self):
        with open(os.path.join(self.audio_dir, "menu_blip.ogg"), "wb") as handle:
            handle.write(build_ogg(seconds=0.2))
        problems = importer.check_audio(self.manifest, self.audio_dir)
        self.assertTrue(any("does not match a slot" in problem for problem in problems))

    def test_check_audio_flags_two_files_for_one_slot(self):
        for suffix in (".ogg", ".wav"):
            with open(os.path.join(self.audio_dir, "ui_click" + suffix), "wb") as handle:
                handle.write(build_ogg(seconds=0.2))
        problems = importer.check_audio(self.manifest, self.audio_dir)
        self.assertTrue(any("two files claim slot" in problem for problem in problems))

    def test_check_audio_flags_a_manifest_row_without_a_clip(self):
        importer.upsert_audio_manifest(self.manifest, self.entry(), "a" * 64,
                                       {"codec": "vorbis", "channels": 2, "sample_rate": 44100,
                                        "duration": 0.2},
                                       "Assets/Wayfinder/Resources/Audio/ui_click.ogg")
        problems = importer.check_audio(self.manifest, self.audio_dir)
        self.assertTrue(any("no clip in Resources/Audio" in problem for problem in problems))

    # ------------------------------------------------------------------------- contract, not memory

    def test_the_slot_table_matches_audioclipslots_cs(self):
        source = os.path.join(ROOT, "Assets", "Wayfinder", "Scripts", "Core", "AudioClipSlots.cs")
        with open(source, encoding="utf-8") as handle:
            text = handle.read()
        declared = re.findall(r'public const string \w+ = "([a-z_]+)";', text)
        self.assertEqual(list(importer.AUDIO_SLOTS), declared,
                         "the importer's slot table must mirror AudioClipSlots.cs exactly")

    def test_the_repository_ships_only_verified_clips(self):
        audio_dir = os.path.join(ROOT, "Assets", "Wayfinder", "Resources", "Audio")
        problems = importer.check_audio(os.path.join(ROOT, "Docs", "ASSET_MANIFEST.csv"), audio_dir)
        self.assertEqual([], problems)

        shipped = sorted(name for name in os.listdir(audio_dir) if name.endswith((".ogg", ".wav")))
        self.assertGreaterEqual(len(shipped), 7, "M5 imports seven CC0 clips")
        self.assertLess(sum(os.path.getsize(os.path.join(audio_dir, name)) for name in shipped),
                        10 * 1024 * 1024, "Resources/Audio stays well under the 10 MB APK budget")


if __name__ == "__main__":
    unittest.main()
